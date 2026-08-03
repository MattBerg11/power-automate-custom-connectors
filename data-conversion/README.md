# Data Conversion Custom Connector

## Overview

A utility connector for data conversion operations. Convert CSV to JSON, JSON to CSV, parse XLSX files, and convert HTML to plain text.

## Operations

| Operation ID | Method | Path          | Summary                    |
| ------------ | ------ | ------------- | -------------------------- |
| CsvToJson    | POST   | /csv/toJson   | Convert CSV to JSON        |
| JsonToCsv    | POST   | /json/toCsv   | Convert JSON to CSV        |
| ParseCsvRow  | POST   | /csv/parseRow | Parse a CSV row            |
| XlsxToCsv    | POST   | /xlsx/toCsv   | Convert XLSX to CSV        |
| XlsxToJson   | POST   | /xlsx/toJson  | Convert XLSX to JSON       |

## Setup

1. Import the connector into your Power Platform environment.
2. If needed, update iconUri and iconUriDark in apiProperties.json.
3. Connector ID is tracked in ../.env under key DATA_CONVERTER_ID.

## Deployment (PAC CLI)

```bash
pac connector create --api-definition-file apiDefinition.swagger.json --api-properties-file apiProperties.json --script-file script.csx
pac connector update --connector-id {connector-id} --api-definition-file apiDefinition.swagger.json --api-properties-file apiProperties.json --script-file script.csx
```

## Files

- apiDefinition.swagger.json: OpenAPI 2.0 connector definition.
- apiProperties.json: Connector properties, metadata, and authentication configuration.
- script.csx: Custom C# script implementation for connector operations.
