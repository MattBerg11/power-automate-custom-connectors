# Matt's API-Less Custom Connectors

There are many connectors within Power Automate that require a paid API subscription to a third-party service to use for functionality that we should expect to be provided out of the box by Microsoft. Typically 'low coders' will then either have to use these API's, or create convoluted flows to achieve the same result.

This repository of connectors provides API-less alternatives, allowing you to leverage pro-code level processing that can perform more complex operations without the need for these paid third-party APIs.

## Connectors

| Folder | What it does |
| --- | --- |
| [data-utilities](data-utilities/README.md) | CSV / JSON / XLSX conversion, plus JSON object and array helpers |

## Structure

Each connector lives in its own top-level folder. Scripts and checks find connectors automatically, so a new folder needs no other wiring.

```
power-automate-custom-connectors/
├── assets/icon.png                  # Shared icon (a connector's own icon.png wins if present)
├── data-utilities/
│   ├── apiDefinition.swagger.json   # OpenAPI 2.0 definition. info.title = connector name
│   ├── apiProperties.json           # Auth, brand color, scriptOperations
│   ├── script.csx                   # Custom code (where the magic happens)
│   ├── test-cases.json              # Sample requests + expected responses
│   └── README.md
├── scripts/deploy.ps1               # Create or update connectors in an environment
├── tests/                           # Pre-deploy checks (compile script.csx, run test cases)
└── .github/workflows/               # validate.yml (PRs) and deploy.yml (manual)
```

## Before deploying: run the checks

```bash
dotnet run --project tests/ConnectorTests
```

- Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Compiles each `script.csx` the way the platform does (netstandard2.0, allowed namespaces only). The platform only says "internal server error" when a script doesn't compile, so this is the real error message.
- Runs every request in `test-cases.json` and compares the response
- Checks the definition files agree (operationIds, `scriptOperations`, icon size)
- Runs automatically on every PR and before every GitHub deploy

## Deploying

`scripts/deploy.ps1` creates or updates each connector:

- Finds the connector in the environment by its name (`info.title`)
- Updates it if it exists, creates it inside your solution if not
- Saves nothing locally: no `.env`, no connector IDs to track. Works the same from any machine or from GitHub.

Connectors have to live in a **solution**, because `pac connector list` only sees solution-aware connectors. That's also what lets you move them between environments later.

### One-time setup

1. Install PowerShell 7 and the Power Platform CLI: `dotnet tool install --global Microsoft.PowerApps.CLI.Tool`
2. In [make.powerapps.com](https://make.powerapps.com) > Solutions > **New solution**, create an unmanaged solution (e.g. `MattsToolbox`). Note its **unique name**.
3. Already created a connector the old way? Add it to the solution (**Add existing > Automation > Custom connector**). Otherwise the script won't see it and will create a duplicate.

### Deploy from your machine

```powershell
pac auth create --environment https://yourorg.crm.dynamics.com   # once per environment

./scripts/deploy.ps1 -Solution MattsToolbox -WhatIf                 # preview
./scripts/deploy.ps1 -Solution MattsToolbox                         # all connectors
./scripts/deploy.ps1 -Solution MattsToolbox -Connector data-utilities
```

- `-Environment <url>` targets a different environment than the active auth profile
- `PP_SOLUTION` / `PP_ENVIRONMENT` env vars work in place of the parameters

### Deploy from GitHub

Actions > **Deploy** > Run workflow: pick an environment, optionally a connector, optionally "preview only". It runs the checks first.

Setup, once per Power Platform environment (no secrets needed, it uses GitHub's OIDC sign-in):

1. **Entra ID**: create an app registration. Under Certificates & secrets > Federated credentials, add one for "GitHub Actions deploying Azure resources":
   - Organization / repo: `MattBerg11` / `power-automate-custom-connectors`
   - Entity type: **Environment**, name: e.g. `dev` (must match step 3)
2. **Power Platform admin center** > your environment > Settings > Users + permissions > **Application users**: add the app with the **System Administrator** role.
3. **GitHub** > Settings > Environments > New environment (e.g. `dev`) with these variables:

   | Variable | Value |
   | --- | --- |
   | `PP_TENANT_ID` | Directory (tenant) ID |
   | `PP_CLIENT_ID` | App registration's Application (client) ID |
   | `PP_ENVIRONMENT_URL` | e.g. `https://yourorg.crm.dynamics.com` |
   | `PP_SOLUTION` | Solution unique name |

Want auto-deploy on merge to main? Add a `push: branches: [main]` trigger to `deploy.yml` with a default environment.

## Adding a connector

1. New top-level folder with `apiDefinition.swagger.json` and `apiProperties.json` (plus `script.csx` if it uses custom code)
2. Add a `test-cases.json` (copy the format from `data-utilities`)
3. Run the checks, then deploy

`test-cases.json` format: `status` defaults to 200, and `expect` only compares the properties you list.

```json
[
  {
    "name": "CsvToJson: quoted field",
    "operationId": "CsvToJson",
    "body": { "csv": "name\n\"Smith, J\"" },
    "expect": { "count": 1 }
  }
]
```
