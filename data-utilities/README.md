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
