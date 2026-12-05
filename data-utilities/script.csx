public class Script : ScriptBase
{
    public override async Task<HttpResponseMessage> ExecuteAsync()
    {
        try
        {
            return await Dispatch(GetOperationId()).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Without this, the platform turns any exception into an opaque 500.
            return ErrorResponse($"{this.Context.OperationId} failed: {ex.Message}");
        }
    }

    // Known platform issue: in some regions OperationId arrives base64-encoded.
    // https://learn.microsoft.com/connectors/custom-connectors/write-code#general-known-issues-and-limitations
    private string GetOperationId()
    {
        var operationId = this.Context.OperationId;
        try
        {
            var decoded = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(operationId));
            if (decoded.All(char.IsLetterOrDigit)) return decoded;
        }
        catch (FormatException)
        {
        }
        return operationId;
    }

    private async Task<HttpResponseMessage> Dispatch(string operationId)
    {
        switch (operationId)
        {
            case "CsvToJson":
                return await HandleCsvToJson().ConfigureAwait(false);
            case "JsonToCsv":
                return await HandleJsonToCsv().ConfigureAwait(false);
            case "ParseCsvRow":
                return await HandleParseCsvRow().ConfigureAwait(false);
            case "XlsxToJson":
                return await HandleXlsxToJson().ConfigureAwait(false);
            case "XlsxToCsv":
                return await HandleXlsxToCsv().ConfigureAwait(false);
            case "UnionArrays":
                return await HandleUnionArrays().ConfigureAwait(false);
            case "FlattenJson":
                return await HandleFlattenJson().ConfigureAwait(false);
            case "PickProperties":
                return await HandlePickProperties().ConfigureAwait(false);
            case "OmitProperties":
                return await HandleOmitProperties().ConfigureAwait(false);
            case "DeepMerge":
                return await HandleDeepMerge().ConfigureAwait(false);
            case "JsonToQueryString":
                return await HandleJsonToQueryString().ConfigureAwait(false);
            default:
                return ErrorResponse($"Unknown operation: {operationId}");
        }
    }

    // Empty means comma. Accepts a literal "\t" (what you get typing it in the flow designer) as tab.
    private char GetDelimiter(JObject body)
    {
        var value = (string)body["delimiter"];
        if (string.IsNullOrEmpty(value)) return ',';
        if (value == "\\t") return '\t';
        return value[0];
    }

    // Accepts a base64 string, or a file content object ({"$content": "..."}) passed straight from another action.
    private string GetFileContent(JObject body)
    {
        var token = body["fileContent"];
        if (token is JObject fileObject) return (string)fileObject["$content"];
        return (string)token;
    }

    private async Task<JObject> ReadBody()
    {
        var contentAsString = await this.Context.Request.Content
            .ReadAsStringAsync()
            .ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(contentAsString))
        {
            return null;
        }

        return JObject.Parse(contentAsString);
    }

    private HttpResponseMessage ErrorResponse(string message)
    {
        return new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = CreateJsonContent(new JObject
            {
                ["error"] = message
            }.ToString())
        };
    }

    private HttpResponseMessage OkResponse(JObject responseBody)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = CreateJsonContent(responseBody.ToString())
        };
    }

    // --- CSV Parsing Helpers ---

    private List<string> ParseCsvLine(string line, char delimiter)
    {
        var fields = new List<string>();
        bool inQuotes = false;
        var current = new System.Text.StringBuilder();

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];

            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    current.Append(c);
                }
            }
            else
            {
                if (c == '"')
                {
                    inQuotes = true;
                }
                else if (c == delimiter)
                {
                    fields.Add(current.ToString());
                    current.Clear();
                }
                else
                {
                    current.Append(c);
                }
            }
        }

        fields.Add(current.ToString());
        return fields;
    }

    private string EscapeCsvField(string field, char delimiter)
    {
        if (field == null) return "";
        if (field.Contains(delimiter.ToString()) || field.Contains("\"") || field.Contains("\n") || field.Contains("\r"))
        {
            return "\"" + field.Replace("\"", "\"\"") + "\"";
        }
        return field;
    }

    private string[] SplitCsvLines(string csv)
    {
        var lines = new List<string>();
        bool inQuotes = false;
        var current = new System.Text.StringBuilder();

        for (int i = 0; i < csv.Length; i++)
        {
            char c = csv[i];

            if (c == '"')
            {
                inQuotes = !inQuotes;
                current.Append(c);
            }
            else if ((c == '\r' || c == '\n') && !inQuotes)
            {
                if (current.Length > 0)
                {
                    lines.Add(current.ToString());
                    current.Clear();
                }
                if (c == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n')
                {
                    i++;
                }
            }
            else
            {
                current.Append(c);
            }
        }

        if (current.Length > 0)
        {
            lines.Add(current.ToString());
        }

        return lines.ToArray();
    }

    // --- CsvToJson ---

    private async Task<HttpResponseMessage> HandleCsvToJson()
    {
        JObject body;
        try { body = await ReadBody().ConfigureAwait(false); }
        catch (JsonReaderException) { return ErrorResponse("Request body contains invalid JSON."); }

        if (body == null) return ErrorResponse("Request body is missing or empty.");

        var csv = (string)body["csv"];
        if (string.IsNullOrEmpty(csv)) return ErrorResponse("'csv' is required.");

        var delimiter = GetDelimiter(body);
        var hasHeaders = body["hasHeaders"]?.Value<bool>() ?? true;

        var lines = SplitCsvLines(csv);
        if (lines.Length == 0) return ErrorResponse("CSV content is empty.");

        var result = new JArray();
        string[] headers = null;

        int startIndex = 0;
        if (hasHeaders)
        {
            headers = ParseCsvLine(lines[0], delimiter).ToArray();
            startIndex = 1;
        }

        for (int i = startIndex; i < lines.Length; i++)
        {
            var fields = ParseCsvLine(lines[i], delimiter);

            if (hasHeaders && headers != null)
            {
                var obj = new JObject();
                for (int j = 0; j < headers.Length && j < fields.Count; j++)
                {
                    obj[headers[j]] = fields[j];
                }
                result.Add(obj);
            }
            else
            {
                var arr = new JArray();
                foreach (var field in fields) arr.Add(field);
                result.Add(arr);
            }
        }

        return OkResponse(new JObject
        {
            ["result"] = result,
            ["count"] = result.Count
        });
    }

    // --- JsonToCsv ---

    private async Task<HttpResponseMessage> HandleJsonToCsv()
    {
        JObject body;
        try { body = await ReadBody().ConfigureAwait(false); }
        catch (JsonReaderException) { return ErrorResponse("Request body contains invalid JSON."); }

        if (body == null) return ErrorResponse("Request body is missing or empty.");

        var data = body["data"] as JArray;
        if (data == null || data.Count == 0) return ErrorResponse("'data' is required and must be a non-empty array.");

        var delimiter = GetDelimiter(body);
        var includeHeaders = body["includeHeaders"]?.Value<bool>() ?? true;

        // Collect all unique property names across all objects
        var allKeys = new List<string>();
        var keySet = new HashSet<string>();
        foreach (var item in data)
        {
            if (item is JObject obj)
            {
                foreach (var prop in obj.Properties())
                {
                    if (keySet.Add(prop.Name))
                    {
                        allKeys.Add(prop.Name);
                    }
                }
            }
        }

        // Joined with "\n" (not AppendLine) so output doesn't depend on the host OS,
        // and an empty last field isn't lost to TrimEnd.
        var lines = new List<string>();

        if (includeHeaders && allKeys.Count > 0)
        {
            lines.Add(string.Join(delimiter.ToString(),
                allKeys.Select(k => EscapeCsvField(k, delimiter))));
        }

        int rowCount = 0;
        foreach (var item in data)
        {
            if (item is JObject obj)
            {
                var values = allKeys.Select(k =>
                {
                    var val = obj[k];
                    return val == null || val.Type == JTokenType.Null
                        ? ""
                        : val.ToString();
                });
                lines.Add(string.Join(delimiter.ToString(),
                    values.Select(v => EscapeCsvField(v, delimiter))));
                rowCount++;
            }
        }

        return OkResponse(new JObject
        {
            ["result"] = string.Join("\n", lines),
            ["rowCount"] = rowCount
        });
    }

    // --- ParseCsvRow ---

    private async Task<HttpResponseMessage> HandleParseCsvRow()
    {
        JObject body;
        try { body = await ReadBody().ConfigureAwait(false); }
        catch (JsonReaderException) { return ErrorResponse("Request body contains invalid JSON."); }

        if (body == null) return ErrorResponse("Request body is missing or empty.");

        var row = (string)body["row"];
        if (row == null) return ErrorResponse("'row' is required.");

        var delimiter = GetDelimiter(body);
        var fields = ParseCsvLine(row, delimiter);

        var values = new JArray();
        foreach (var field in fields) values.Add(field);

        return OkResponse(new JObject
        {
            ["values"] = values,
            ["count"] = values.Count
        });
    }

    // --- XLSX Parsing Helpers ---

    private List<List<string>> ParseXlsxSheet(byte[] fileBytes, string sheetName, out string parsedSheetName)
    {
        parsedSheetName = null;
        var rows = new List<List<string>>();

        using (var stream = new System.IO.MemoryStream(fileBytes))
        using (var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Read))
        {
            // Parse shared strings
            var sharedStrings = new List<string>();
            var sst = archive.GetEntry("xl/sharedStrings.xml");
            if (sst != null)
            {
                using (var sstStream = sst.Open())
                {
                    var sstDoc = System.Xml.Linq.XDocument.Load(sstStream);
                    var ns = sstDoc.Root.Name.Namespace;
                    foreach (var si in sstDoc.Descendants(ns + "si"))
                    {
                        sharedStrings.Add(si.Value);
                    }
                }
            }

            // Find the sheet
            string sheetPath = null;
            var wbEntry = archive.GetEntry("xl/workbook.xml");
            if (wbEntry != null)
            {
                using (var wbStream = wbEntry.Open())
                {
                    var wbDoc = System.Xml.Linq.XDocument.Load(wbStream);
                    var ns = wbDoc.Root.Name.Namespace;
                    var sheets = wbDoc.Descendants(ns + "sheet").ToList();

                    System.Xml.Linq.XElement targetSheet = null;
                    if (!string.IsNullOrEmpty(sheetName))
                    {
                        targetSheet = sheets.FirstOrDefault(s =>
                            string.Equals((string)s.Attribute("name"), sheetName, StringComparison.OrdinalIgnoreCase));
                    }

                    if (targetSheet == null)
                    {
                        targetSheet = sheets.FirstOrDefault();
                    }

                    if (targetSheet != null)
                    {
                        parsedSheetName = (string)targetSheet.Attribute("name");
                        var rNs = System.Xml.Linq.XNamespace.Get("http://schemas.openxmlformats.org/officeDocument/2006/relationships");
                        var rId = (string)targetSheet.Attribute(rNs + "id");

                        // Resolve sheet path from relationships
                        var relsEntry = archive.GetEntry("xl/_rels/workbook.xml.rels");
                        if (relsEntry != null)
                        {
                            using (var relsStream = relsEntry.Open())
                            {
                                var relsDoc = System.Xml.Linq.XDocument.Load(relsStream);
                                var rel = relsDoc.Descendants().FirstOrDefault(e =>
                                    (string)e.Attribute("Id") == rId);
                                if (rel != null)
                                {
                                    // Target is usually relative to xl/, but some tools write an absolute "/xl/..." path.
                                    var target = (string)rel.Attribute("Target");
                                    sheetPath = target.StartsWith("/") ? target.TrimStart('/') : "xl/" + target;
                                }
                            }
                        }
                    }
                }
            }

            if (sheetPath == null)
            {
                sheetPath = "xl/worksheets/sheet1.xml";
                parsedSheetName = parsedSheetName ?? "Sheet1";
            }

            var sheetEntry = archive.GetEntry(sheetPath);
            if (sheetEntry == null) return rows;

            using (var sheetStream = sheetEntry.Open())
            {
                var sheetDoc = System.Xml.Linq.XDocument.Load(sheetStream);
                var ns = sheetDoc.Root.Name.Namespace;

                foreach (var row in sheetDoc.Descendants(ns + "row"))
                {
                    var cells = row.Elements(ns + "c").ToList();
                    if (cells.Count == 0) continue;

                    // Determine column count from cell references
                    var rowValues = new List<string>();
                    foreach (var cell in cells)
                    {
                        var cellRef = (string)cell.Attribute("r");
                        var colIndex = CellRefToColumnIndex(cellRef);

                        // Pad with empty strings if there are gaps
                        while (rowValues.Count <= colIndex)
                        {
                            rowValues.Add("");
                        }

                        var type = (string)cell.Attribute("t");
                        var valueEl = cell.Element(ns + "v");
                        string cellValue = "";

                        if (valueEl != null)
                        {
                            if (type == "s")
                            {
                                int idx = int.Parse(valueEl.Value);
                                cellValue = idx < sharedStrings.Count ? sharedStrings[idx] : "";
                            }
                            else
                            {
                                cellValue = valueEl.Value;
                            }
                        }
                        else
                        {
                            var inlineStr = cell.Element(ns + "is");
                            if (inlineStr != null)
                            {
                                cellValue = inlineStr.Value;
                            }
                        }

                        rowValues[colIndex] = cellValue;
                    }

                    rows.Add(rowValues);
                }
            }
        }

        return rows;
    }

    private int CellRefToColumnIndex(string cellRef)
    {
        int col = 0;
        foreach (char c in cellRef)
        {
            if (char.IsLetter(c))
            {
                col = col * 26 + (char.ToUpper(c) - 'A' + 1);
            }
            else
            {
                break;
            }
        }
        return col - 1;
    }

    // --- XlsxToJson ---

    private async Task<HttpResponseMessage> HandleXlsxToJson()
    {
        JObject body;
        try { body = await ReadBody().ConfigureAwait(false); }
        catch (JsonReaderException) { return ErrorResponse("Request body contains invalid JSON."); }

        if (body == null) return ErrorResponse("Request body is missing or empty.");

        var fileContent = GetFileContent(body);
        if (string.IsNullOrEmpty(fileContent)) return ErrorResponse("'fileContent' is required.");

        var sheetName = (string)body["sheetName"];

        byte[] fileBytes;
        try
        {
            fileBytes = Convert.FromBase64String(fileContent);
        }
        catch (FormatException)
        {
            return ErrorResponse("'fileContent' must be valid base64.");
        }

        string parsedSheetName;
        List<List<string>> rows;
        try
        {
            rows = ParseXlsxSheet(fileBytes, sheetName, out parsedSheetName);
        }
        catch (Exception ex)
        {
            return ErrorResponse($"Failed to parse XLSX file: {ex.Message}");
        }

        if (rows.Count == 0)
        {
            return OkResponse(new JObject
            {
                ["result"] = new JArray(),
                ["sheetName"] = parsedSheetName ?? "",
                ["count"] = 0
            });
        }

        // First row is headers
        var headers = rows[0];
        var result = new JArray();

        for (int i = 1; i < rows.Count; i++)
        {
            var obj = new JObject();
            for (int j = 0; j < headers.Count; j++)
            {
                var key = !string.IsNullOrEmpty(headers[j]) ? headers[j] : $"Column{j + 1}";
                var value = j < rows[i].Count ? rows[i][j] : "";
                obj[key] = value;
            }
            result.Add(obj);
        }

        return OkResponse(new JObject
        {
            ["result"] = result,
            ["sheetName"] = parsedSheetName ?? "",
            ["count"] = result.Count
        });
    }

    // --- XlsxToCsv ---

    private async Task<HttpResponseMessage> HandleXlsxToCsv()
    {
        JObject body;
        try { body = await ReadBody().ConfigureAwait(false); }
        catch (JsonReaderException) { return ErrorResponse("Request body contains invalid JSON."); }

        if (body == null) return ErrorResponse("Request body is missing or empty.");

        var fileContent = GetFileContent(body);
        if (string.IsNullOrEmpty(fileContent)) return ErrorResponse("'fileContent' is required.");

        var sheetName = (string)body["sheetName"];
        var delimiter = GetDelimiter(body);

        byte[] fileBytes;
        try
        {
            fileBytes = Convert.FromBase64String(fileContent);
        }
        catch (FormatException)
        {
            return ErrorResponse("'fileContent' must be valid base64.");
        }

        string parsedSheetName;
        List<List<string>> rows;
        try
        {
            rows = ParseXlsxSheet(fileBytes, sheetName, out parsedSheetName);
        }
        catch (Exception ex)
        {
            return ErrorResponse($"Failed to parse XLSX file: {ex.Message}");
        }

        var lines = rows
            .Select(row => string.Join(delimiter.ToString(), row.Select(v => EscapeCsvField(v, delimiter))))
            .ToList();

        // Header row isn't counted
        int rowCount = Math.Max(lines.Count - 1, 0);

        return OkResponse(new JObject
        {
            ["result"] = string.Join("\n", lines),
            ["sheetName"] = parsedSheetName ?? "",
            ["rowCount"] = rowCount
        });
    }

    // --- UnionArrays ---

    private async Task<HttpResponseMessage> HandleUnionArrays()
    {
        JObject body;
        try { body = await ReadBody().ConfigureAwait(false); }
        catch (JsonReaderException) { return ErrorResponse("Request body contains invalid JSON."); }

        if (body == null) return ErrorResponse("Request body is missing or empty.");

        var arrays = body["arrays"] as JArray;
        var result = new JArray();

        if (arrays != null)
        {
            foreach (var item in arrays)
            {
                if (item is JArray innerArray)
                {
                    foreach (var element in innerArray)
                    {
                        result.Add(element.DeepClone());
                    }
                }
            }
        }

        return OkResponse(new JObject
        {
            ["result"] = result,
            ["count"] = result.Count
        });
    }

    // --- FlattenJson ---

    private async Task<HttpResponseMessage> HandleFlattenJson()
    {
        JObject body;
        try { body = await ReadBody().ConfigureAwait(false); }
        catch (JsonReaderException) { return ErrorResponse("Request body contains invalid JSON."); }

        if (body == null) return ErrorResponse("Request body is missing or empty.");

        var obj = body["object"] as JObject;
        if (obj == null) return ErrorResponse("'object' property is required and must be a JSON object.");

        var separator = (string)body["separator"] ?? ".";
        var flattened = new JObject();
        FlattenObject(obj, "", separator, flattened);

        return OkResponse(new JObject
        {
            ["result"] = flattened
        });
    }

    private void FlattenObject(JToken token, string prefix, string separator, JObject result)
    {
        if (token is JObject obj)
        {
            foreach (var property in obj.Properties())
            {
                var key = string.IsNullOrEmpty(prefix)
                    ? property.Name
                    : prefix + separator + property.Name;
                FlattenObject(property.Value, key, separator, result);
            }
        }
        else if (token is JArray array)
        {
            for (int i = 0; i < array.Count; i++)
            {
                var key = string.IsNullOrEmpty(prefix)
                    ? i.ToString()
                    : prefix + separator + i.ToString();
                FlattenObject(array[i], key, separator, result);
            }
        }
        else
        {
            result[prefix] = token.DeepClone();
        }
    }

    // --- PickProperties ---

    private async Task<HttpResponseMessage> HandlePickProperties()
    {
        JObject body;
        try { body = await ReadBody().ConfigureAwait(false); }
        catch (JsonReaderException) { return ErrorResponse("Request body contains invalid JSON."); }

        if (body == null) return ErrorResponse("Request body is missing or empty.");

        var obj = body["object"] as JObject;
        var props = body["properties"] as JArray;

        if (obj == null || props == null)
            return ErrorResponse("'object' and 'properties' are both required.");

        var result = new JObject();
        foreach (var prop in props)
        {
            var name = prop.Value<string>();
            if (name != null && obj[name] != null)
            {
                result[name] = obj[name].DeepClone();
            }
        }

        return OkResponse(new JObject
        {
            ["result"] = result
        });
    }

    // --- OmitProperties ---

    private async Task<HttpResponseMessage> HandleOmitProperties()
    {
        JObject body;
        try { body = await ReadBody().ConfigureAwait(false); }
        catch (JsonReaderException) { return ErrorResponse("Request body contains invalid JSON."); }

        if (body == null) return ErrorResponse("Request body is missing or empty.");

        var obj = body["object"] as JObject;
        var props = body["properties"] as JArray;

        if (obj == null || props == null)
            return ErrorResponse("'object' and 'properties' are both required.");

        var omitSet = new HashSet<string>();
        foreach (var prop in props)
        {
            var name = prop.Value<string>();
            if (name != null) omitSet.Add(name);
        }

        var result = new JObject();
        foreach (var property in obj.Properties())
        {
            if (!omitSet.Contains(property.Name))
            {
                result[property.Name] = property.Value.DeepClone();
            }
        }

        return OkResponse(new JObject
        {
            ["result"] = result
        });
    }

    // --- DeepMerge ---

    private async Task<HttpResponseMessage> HandleDeepMerge()
    {
        JObject body;
        try { body = await ReadBody().ConfigureAwait(false); }
        catch (JsonReaderException) { return ErrorResponse("Request body contains invalid JSON."); }

        if (body == null) return ErrorResponse("Request body is missing or empty.");

        var target = body["target"] as JObject;
        var source = body["source"] as JObject;

        if (target == null || source == null)
            return ErrorResponse("'target' and 'source' are both required and must be JSON objects.");

        var merged = (JObject)target.DeepClone();
        MergeInto(merged, source);

        return OkResponse(new JObject
        {
            ["result"] = merged
        });
    }

    private void MergeInto(JObject target, JObject source)
    {
        foreach (var property in source.Properties())
        {
            var targetProp = target[property.Name];

            if (targetProp is JObject targetObj && property.Value is JObject sourceObj)
            {
                MergeInto(targetObj, sourceObj);
            }
            else
            {
                target[property.Name] = property.Value.DeepClone();
            }
        }
    }

    // --- JsonToQueryString ---

    private async Task<HttpResponseMessage> HandleJsonToQueryString()
    {
        JObject body;
        try { body = await ReadBody().ConfigureAwait(false); }
        catch (JsonReaderException) { return ErrorResponse("Request body contains invalid JSON."); }

        if (body == null) return ErrorResponse("Request body is missing or empty.");

        var obj = body["object"] as JObject;
        if (obj == null) return ErrorResponse("'object' property is required and must be a JSON object.");

        var parts = new List<string>();
        foreach (var property in obj.Properties())
        {
            var key = Uri.EscapeDataString(property.Name);
            var value = property.Value.Type == JTokenType.Null
                ? ""
                : Uri.EscapeDataString(property.Value.ToString());
            parts.Add($"{key}={value}");
        }

        return OkResponse(new JObject
        {
            ["result"] = string.Join("&", parts)
        });
    }
}
