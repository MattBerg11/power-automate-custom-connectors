# Data Utilities Custom Connector

## Overview

A comprehensive utility connector for data conversion and manipulation in Power Automate.

## Operations

### Data Conversion

| Operation ID | Method | Path          | Summary                    |
| ------------ | ------ | ------------- | -------------------------- |
| CsvToJson    | POST   | /csv/toJson   | Convert CSV to JSON        |
| JsonToCsv    | POST   | /json/toCsv   | Convert JSON to CSV        |
| ParseCsvRow  | POST   | /csv/parseRow | Parse a CSV row            |
| XlsxToCsv    | POST   | /xlsx/toCsv   | Convert XLSX to CSV        |
| XlsxToJson   | POST   | /xlsx/toJson  | Convert XLSX to JSON       |

### JSON & Array Utilities

| Operation ID      | Method | Path         | Summary                      |
| ----------------- | ------ | ------------ | ---------------------------- |
| UnionArrays       | POST   | /union       | Union arrays                 |
| FlattenJson       | POST   | /flatten     | Flatten JSON object          |
| PickProperties    | POST   | /pick        | Pick properties from object  |
| OmitProperties    | POST   | /omit        | Omit properties from object  |
| DeepMerge         | POST   | /merge       | Deep merge objects           |
| JsonToQueryString | POST   | /querystring | Convert JSON to query string |

## Notes

- **Delimiter**: any single character. Blank means comma. Type `\t` for tab.
- **File Content** (XLSX operations): a base64 string, or the file content output of another action (e.g. SharePoint "Get file content") passed straight in.
- **CSV output** uses `\n` line endings.
- **UnionArrays** concatenates in order and keeps duplicates.
- **Errors** come back as a 400 with `{ "error": "..." }`.
- Examples of every operation: [test-cases.json](test-cases.json)
