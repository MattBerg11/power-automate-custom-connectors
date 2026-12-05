---
name: connector-scaffold
description: "Scaffold a new Power Platform custom connector. Use when creating connector definitions, apiDefinition.swagger.json, apiProperties.json, or connector project structure."
argument-hint: "ConnectorName TargetAPIBaseUrl (e.g., my-weather-api https://api.weather.com)"
---

# Custom Connector Scaffolder

## When to Use
- Creating a new custom connector from scratch
- Setting up connector folder structure with all required files
- Generating OpenAPI 2.0 definitions from an API description

## Procedure

### New Connector Scaffold
1. Create a top-level folder `{connector-name}/` (kebab-case) next to `data-utilities/`
2. Generate `apiDefinition.swagger.json`:
   - OpenAPI 2.0 format with `swagger: "2.0"`
   - Set `host`, `basePath`, `schemes: ["https"]`
   - Add `info` with title, description, version
   - Add `x-ms-connector-metadata` with category and brandColor
   - Create at least one operation with unique `operationId`
   - Include `x-ms-summary` on all parameters
   - Define response schemas with types and descriptions
3. Generate `apiProperties.json`:
   - Set authentication type (apiKey, oauth2, or aad)
   - Configure icon references
   - Add policy template instances if needed
4. Generate `README.md` with:
   - Connector description
   - Prerequisites and setup steps
   - Authentication configuration instructions
   - PAC CLI deployment commands

### Adding Operations
1. Add new path + operation in `apiDefinition.swagger.json`
2. Ensure unique `operationId`
3. Add `x-ms-summary` and `x-ms-visibility` on all parameters
4. Define request body schema (if POST/PUT/PATCH)
5. Define complete response schema

### Custom code (script.csx)
1. Class must be `public class Script : ScriptBase`; only the platform's allowed namespaces work
2. List the operations it handles in `scriptOperations` in `apiProperties.json`
3. Add a `test-cases.json` with at least one case per operation (format in the root README)

### Check and deploy
1. `dotnet run --project tests/ConnectorTests` (compiles the script and runs test cases)
2. `./scripts/deploy.ps1 -Solution <solution unique name> -WhatIf`, then without `-WhatIf`
