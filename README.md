# Matt's API-Less Custom Connectors

There are many connectors within Power Automate that require a paid API subscription to a third-party service to use for functionality that we should expect to be provided out of the box by Microsoft. Typically 'low coders' will then either have to use these API's, or create convoluted flows to achieve the same result.

This repository of connectors provides API-less alternatives, allowing you to leverage pro-code level processing that can perform more complex operations without the need for these paid third-party APIs.

## Structure

Each connector lives in its own folder, and will have an associated README for more direct documentation on the connector's functionality, usage, and any specific configuration details.

```
power-automate-custom-connectors/
├── assets/                           # Shared assets (icons, etc.)
├── data-conversion/                  # Data utilities connector
│   ├── apiDefinition.swagger.json    # OpenAPI 2.0 definition
│   ├── apiProperties.json            # Auth, icon, policies
│   ├── script.csx                    # Where the magic happens
│   └── README.md                     # Connector specific documentation
├── date-calculator/                  # Date calculation connector
│   ├── apiDefinition.swagger.json
│   ├── apiProperties.json
│   ├── script.csx
│   └── README.md
├── dynamic-content-formatter/        # Dynamic content formatter connector
│   ├── apiDefinition.swagger.json
│   ├── apiProperties.json
│   ├── script.csx
│   └── README.md
├── internal-mail/                    # Internal mail connector
│   ├── apiDefinition.swagger.json
│   ├── apiProperties.json
│   └── README.md
├── regex-utilities/                  # Regular expression utilities connector
│   ├── apiDefinition.swagger.json
│   ├── apiProperties.json
│   ├── script.csx
│   └── README.md
└── scripts/                          
    └── create-connectors.ps1         # PowerShell script to create/update connectors
```

## Deployment

### Power Platform CLI (PAC)
You can manually create or update connectors using the Power Platform CLI (PAC) commands:
```bash
# Create connector
pac connector create --api-definition-file apiDefinition.swagger.json --api-properties-file apiProperties.json

# Update existing connector
pac connector update --connector-id {id} --api-definition-file apiDefinition.swagger.json
```

### Automated Deployment & Upkeep (Recommended)

Use the automation script to create connectors and store generated IDs in `power-automate-custom-connectors/.env`.

```powershell
Set-Location power-automate-custom-connectors
.\scripts\create-connectors.ps1
```

Optional parameters:

- `-DryRun`: preview PAC commands without creating connectors
- `-Connector <name1,name2>`: run only selected connector folders
- `-ContinueOnError:$false`: stop on first failure