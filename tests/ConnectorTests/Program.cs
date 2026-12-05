// Pre-deployment checks for every connector folder in the repo
// (any top-level folder that contains apiDefinition.swagger.json):
//
//   1. Definition files parse and agree with each other.
//   2. script.csx compiles the way the platform compiles it (netstandard2.0,
//      allowed namespaces only). The platform only reports "internal server
//      error" on a compile failure, so this catches it before deploying.
//   3. Requests in test-cases.json return the expected responses.
//
// Usage (from the repo root):
//   dotnet run --project tests/ConnectorTests                    # all connectors
//   dotnet run --project tests/ConnectorTests -- data-utilities  # just one

using System.Net;
using System.Reflection;
using System.Text;
using Basic.Reference.Assemblies;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json.Linq;

var repoRoot = FindRepoRoot();
var only = new HashSet<string>(args, StringComparer.OrdinalIgnoreCase);
var report = new Report(repoRoot);

var connectorDirs = Directory.GetDirectories(repoRoot)
    .Where(d => File.Exists(Path.Combine(d, "apiDefinition.swagger.json")))
    .Where(d => only.Count == 0 || only.Contains(Path.GetFileName(d)))
    .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
    .ToList();

if (connectorDirs.Count == 0)
{
    Console.WriteLine("No connector folders found.");
    return 1;
}

foreach (var dir in connectorDirs)
{
    await CheckConnector(dir);
}

Console.WriteLine();
Console.WriteLine(report.Failures == 0
    ? $"All checks passed ({report.Warnings} warning(s))."
    : $"{report.Failures} check(s) failed, {report.Warnings} warning(s).");
return report.Failures == 0 ? 0 : 1;

// ---------------------------------------------------------------------------

async Task CheckConnector(string dir)
{
    var name = Path.GetFileName(dir);
    Console.WriteLine();
    Console.WriteLine($"== {name}");

    // 1. Definition files -----------------------------------------------------
    var swaggerPath = Path.Combine(dir, "apiDefinition.swagger.json");
    var propsPath = Path.Combine(dir, "apiProperties.json");
    var scriptPath = Path.Combine(dir, "script.csx");
    var casesPath = Path.Combine(dir, "test-cases.json");

    var swagger = ReadJson(swaggerPath) as JObject;
    var props = ReadJson(propsPath) as JObject;
    if (swagger == null || props == null) return;

    report.Check((string)swagger["swagger"] == "2.0", swaggerPath, "swagger is \"2.0\"");
    report.Check(!string.IsNullOrWhiteSpace((string)swagger["info"]?["title"]), swaggerPath,
        "info.title is set (it becomes the connector name and is how deploy.ps1 finds it)");

    var operationIds = (swagger["paths"] as JObject)?.Properties()
        .SelectMany(p => (p.Value as JObject)?.Properties() ?? Enumerable.Empty<JProperty>())
        .Select(op => (string)op.Value["operationId"])
        .ToList() ?? new List<string>();
    report.Check(operationIds.Count > 0 && operationIds.All(id => !string.IsNullOrWhiteSpace(id)), swaggerPath,
        "every operation has an operationId");
    var dupes = operationIds.GroupBy(id => id).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
    report.Check(dupes.Count == 0, swaggerPath, "operationIds are unique", string.Join(", ", dupes));

    report.Check(props["properties"] is JObject, propsPath, "has a top-level \"properties\" object");
    var scriptOps = (props["properties"]?["scriptOperations"] as JArray)?.Select(t => (string)t).ToList()
        ?? new List<string>();
    var unknownScriptOps = scriptOps.Except(operationIds).ToList();
    report.Check(unknownScriptOps.Count == 0, propsPath, "scriptOperations all exist in the swagger",
        string.Join(", ", unknownScriptOps));

    // Icon: connector-specific icon.png wins, otherwise the shared one.
    var iconPath = File.Exists(Path.Combine(dir, "icon.png"))
        ? Path.Combine(dir, "icon.png")
        : Path.Combine(repoRoot, "assets", "icon.png");
    if (report.Check(File.Exists(iconPath), iconPath, "icon exists"))
    {
        var icon = File.ReadAllBytes(iconPath);
        report.Check(icon.Length < 1024 * 1024, iconPath, "icon is under 1 MB", $"{icon.Length / 1024} KB");
        report.Check(icon.Length > 8 && icon[0] == 0x89 && icon[1] == (byte)'P', iconPath, "icon is a PNG");
    }

    if (!File.Exists(scriptPath))
    {
        report.Check(scriptOps.Count == 0, propsPath, "no scriptOperations without a script.csx");
        return;
    }

    var source = File.ReadAllText(scriptPath);
    report.Check(Encoding.UTF8.GetByteCount(source) < 1024 * 1024, scriptPath, "script is under 1 MB");

    // An empty scriptOperations list means "every operation runs through the script".
    var handledOps = scriptOps.Count > 0 ? scriptOps : operationIds;
    var unhandled = handledOps.Where(id => !source.Contains("\"" + id + "\"")).ToList();
    report.Check(unhandled.Count == 0, scriptPath, "script references every script operation",
        "missing: " + string.Join(", ", unhandled));

    // 2. Compile -------------------------------------------------------------
    var scriptType = Compile(name, scriptPath, source);
    if (scriptType == null) return;

    // 3. Test cases ------------------------------------------------------------
    if (!File.Exists(casesPath))
    {
        report.Warn(casesPath, "no test-cases.json, so the script was compiled but not run");
        return;
    }

    if (ReadJson(casesPath) is not JArray cases) return;

    foreach (var testCase in cases.OfType<JObject>())
    {
        await RunCase(scriptType, casesPath, testCase);
    }

    var tested = cases.Select(c => (string)c["operationId"]).ToHashSet();
    var untested = handledOps.Where(id => !tested.Contains(id)).ToList();
    if (untested.Count > 0)
    {
        report.Warn(casesPath, "operations without a test case: " + string.Join(", ", untested));
    }

    // Known platform issue: in some regions OperationId arrives base64-encoded.
    // https://learn.microsoft.com/connectors/custom-connectors/write-code#general-known-issues-and-limitations
    var first = cases.OfType<JObject>().FirstOrDefault();
    if (first != null)
    {
        var plain = await Invoke(scriptType, (string)first["operationId"], first["body"]);
        var encoded = await Invoke(scriptType,
            Convert.ToBase64String(Encoding.UTF8.GetBytes((string)first["operationId"])), first["body"]);
        report.Check(plain.Status == encoded.Status, scriptPath,
            "handles a base64-encoded OperationId (known platform issue)",
            $"got {(int)encoded.Status} instead of {(int)plain.Status}");
    }
}

Type Compile(string connectorName, string scriptPath, string source)
{
    // The platform adds these usings itself; the script file has none.
    // System.Drawing.Drawing2D and System.Drawing.Imaging are also allowed on the
    // platform but aren't part of netstandard2.0, so they're left out here.
    string[] allowedNamespaces =
    {
        "System", "System.Collections", "System.Collections.Generic", "System.Diagnostics",
        "System.IO", "System.IO.Compression", "System.Linq", "System.Net", "System.Net.Http",
        "System.Net.Http.Headers", "System.Net.Security", "System.Security.Authentication",
        "System.Security.Cryptography", "System.Text", "System.Text.RegularExpressions",
        "System.Threading", "System.Threading.Tasks", "System.Web", "System.Xml", "System.Xml.Linq",
        "System.Drawing", "Microsoft.Extensions.Logging", "Newtonsoft.Json", "Newtonsoft.Json.Linq",
    };

    var displayPath = Path.GetRelativePath(repoRoot, scriptPath).Replace('\\', '/');
    var prelude = string.Concat(allowedNamespaces.Select(ns => $"using {ns};\n")) + $"#line 1 \"{displayPath}\"\n";

    // C# 7.3 is the default for netstandard2.0 and the safest bet for what the platform accepts.
    var tree = CSharpSyntaxTree.ParseText(prelude + source,
        new CSharpParseOptions(LanguageVersion.CSharp7_3), path: displayPath);

    var refsDir = Path.Combine(AppContext.BaseDirectory, "refs");
    var references = NetStandard20.References.All
        .Concat(new[]
        {
            MetadataReference.CreateFromFile(Path.Combine(refsDir, "Newtonsoft.Json.dll")),
            MetadataReference.CreateFromFile(Path.Combine(refsDir, "Microsoft.Extensions.Logging.Abstractions.dll")),
            MetadataReference.CreateFromFile(typeof(ScriptBase).Assembly.Location),
        });

    var compilation = CSharpCompilation.Create(
        "ConnectorScript_" + connectorName.Replace('-', '_'),
        new[] { tree },
        references,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

    using var ms = new MemoryStream();
    var result = compilation.Emit(ms);
    var errors = result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();

    if (!report.Check(result.Success, scriptPath, "script compiles", $"{errors.Count} error(s)"))
    {
        foreach (var e in errors.Take(20))
        {
            var span = e.Location.GetMappedLineSpan();
            report.Detail($"{span.Path}:{span.StartLinePosition.Line + 1}: {e.Id} {e.GetMessage()}");
            report.Annotate(span.Path, span.StartLinePosition.Line + 1, $"{e.Id} {e.GetMessage()}");
        }
        return null;
    }

    var type = Assembly.Load(ms.ToArray()).GetType("Script");
    report.Check(type != null && typeof(ScriptBase).IsAssignableFrom(type), scriptPath,
        "defines `public class Script : ScriptBase`");
    return type;
}

async Task RunCase(Type scriptType, string casesPath, JObject testCase)
{
    var caseName = (string)testCase["name"] ?? (string)testCase["operationId"];
    var expectedStatus = (int?)testCase["status"] ?? 200;
    var response = await Invoke(scriptType, (string)testCase["operationId"], testCase["body"]);

    var problems = new List<string>();
    if ((int)response.Status != expectedStatus)
    {
        problems.Add($"status {(int)response.Status}, expected {expectedStatus}");
    }

    if (testCase["expect"] is JObject expect)
    {
        var actual = response.Body as JObject;
        foreach (var prop in expect.Properties())
        {
            var actualValue = actual?[prop.Name];
            if (!JToken.DeepEquals(prop.Value, actualValue))
            {
                problems.Add($"{prop.Name}: expected {Short(prop.Value)}, got {Short(actualValue)}");
            }
        }
    }

    if (response.Error != null) problems.Add(response.Error);

    report.Check(problems.Count == 0, casesPath, caseName, string.Join("; ", problems));
}

async Task<(HttpStatusCode Status, JToken Body, string Error)> Invoke(Type scriptType, string operationId, JToken body)
{
    var script = (ScriptBase)Activator.CreateInstance(scriptType);
    script.Context = new TestContext(operationId, body);
    try
    {
        var response = await script.ExecuteAsync();
        var text = response.Content == null ? "" : await response.Content.ReadAsStringAsync();
        JToken parsed = null;
        try { parsed = string.IsNullOrWhiteSpace(text) ? null : JToken.Parse(text); }
        catch (Newtonsoft.Json.JsonReaderException) { return (response.StatusCode, null, "response is not JSON: " + Short(text)); }
        return (response.StatusCode, parsed, null);
    }
    catch (Exception ex)
    {
        // On the platform an unhandled exception becomes an opaque 500.
        return (HttpStatusCode.InternalServerError, null, "unhandled " + ex.GetType().Name + ": " + ex.Message);
    }
}

JToken ReadJson(string path)
{
    if (!report.Check(File.Exists(path), path, "file exists")) return null;
    try
    {
        var token = JToken.Parse(File.ReadAllText(path));
        report.Check(true, path, "valid JSON");
        return token;
    }
    catch (Newtonsoft.Json.JsonReaderException ex)
    {
        report.Check(false, path, "valid JSON", ex.Message);
        return null;
    }
}

string FindRepoRoot()
{
    var dir = new DirectoryInfo(Environment.CurrentDirectory);
    while (dir != null && !File.Exists(Path.Combine(dir.FullName, "tests", "ConnectorTests", "ConnectorTests.csproj")))
    {
        dir = dir.Parent;
    }
    return dir?.FullName ?? throw new InvalidOperationException("Run this from inside the repository.");
}

static string Short(object value)
{
    var s = value is JToken t ? t.ToString(Newtonsoft.Json.Formatting.None) : value?.ToString() ?? "null";
    return s.Length > 200 ? s.Substring(0, 200) + "..." : s;
}

sealed class TestContext : IScriptContext
{
    public TestContext(string operationId, JToken body)
    {
        OperationId = operationId;
        Request = new HttpRequestMessage(HttpMethod.Post, "https://localhost/test")
        {
            Content = new StringContent(body?.ToString() ?? "", Encoding.UTF8, "application/json"),
        };
    }

    public string CorrelationId { get; } = Guid.NewGuid().ToString();

    public string OperationId { get; }

    public HttpRequestMessage Request { get; }

    public ILogger Logger => NullLogger.Instance;

    public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        throw new InvalidOperationException("Test cases run offline, so Context.SendAsync isn't available.");
    }
}

sealed class Report
{
    private readonly string _root;
    private readonly bool _github = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";

    public Report(string root) => _root = root;

    public int Failures { get; private set; }

    public int Warnings { get; private set; }

    public bool Check(bool ok, string path, string what, string detail = null)
    {
        if (ok)
        {
            Console.WriteLine($"  ok    {what}");
            return true;
        }

        Failures++;
        var message = string.IsNullOrEmpty(detail) ? what : $"{what} ({detail})";
        Console.WriteLine($"  FAIL  {message}  [{Rel(path)}]");
        Annotate(Rel(path), null, message);
        return false;
    }

    public void Warn(string path, string what)
    {
        Warnings++;
        Console.WriteLine($"  warn  {what}  [{Rel(path)}]");
        if (_github) Console.WriteLine($"::warning file={Rel(path)}::{what}");
    }

    public void Detail(string line) => Console.WriteLine($"          {line}");

    public void Annotate(string file, int? line, string message)
    {
        if (_github) Console.WriteLine($"::error file={file}{(line.HasValue ? ",line=" + line : "")}::{message}");
    }

    private string Rel(string path) => Path.IsPathRooted(path) ? Path.GetRelativePath(_root, path).Replace('\\', '/') : path;
}
