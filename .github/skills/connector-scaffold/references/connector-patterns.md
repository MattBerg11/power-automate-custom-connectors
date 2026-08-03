# Custom Connector Patterns

## apiDefinition.swagger.json Template

```json
{
  "swagger": "2.0",
  "info": {
    "title": "{Connector Name}",
    "description": "{Description of the connector}",
    "version": "1.0.0"
  },
  "host": "api.example.com",
  "basePath": "/v1",
  "schemes": ["https"],
  "consumes": ["application/json"],
  "produces": ["application/json"],
  "x-ms-connector-metadata": [
    {
      "propertyName": "Website",
      "propertyValue": "https://example.com"
    },
    {
      "propertyName": "Privacy policy",
      "propertyValue": "https://example.com/privacy"
    },
    {
      "propertyName": "Categories",
      "propertyValue": "Data"
    }
  ],
  "paths": {
    "/items": {
      "get": {
        "operationId": "ListItems",
        "summary": "List items",
        "description": "Retrieves a list of items",
        "x-ms-visibility": "important",
        "parameters": [
          {
            "name": "status",
            "in": "query",
            "type": "string",
            "x-ms-summary": "Status Filter",
            "x-ms-visibility": "advanced",
            "description": "Filter by status"
          }
        ],
        "responses": {
          "200": {
            "description": "Success",
            "schema": {
              "type": "object",
              "properties": {
                "value": {
                  "type": "array",
                  "items": {
                    "$ref": "#/definitions/Item"
                  }
                }
              }
            }
          }
        }
      }
    }
  },
  "definitions": {
    "Item": {
      "type": "object",
      "properties": {
        "id": {
          "type": "string",
          "description": "Unique identifier",
          "x-ms-summary": "Item ID"
        },
        "name": {
          "type": "string",
          "description": "Item name",
          "x-ms-summary": "Name"
        }
      }
    }
  },
  "securityDefinitions": {
    "api_key": {
      "type": "apiKey",
      "in": "header",
      "name": "X-API-Key"
    }
  },
  "security": [
    {
      "api_key": []
    }
  ]
}
```

## apiProperties.json Template

```json
{
  "properties": {
    "connectionParameters": {
      "api_key": {
        "type": "securestring",
        "uiDefinition": {
          "displayName": "API Key",
          "description": "The API Key for the service",
          "tooltip": "Provide your API Key",
          "constraints": {
            "required": "true",
            "tabIndex": 1
          }
        }
      }
    },
    "iconBrandColor": "#007ee5",
    "capabilities": [],
    "policyTemplateInstances": []
  }
}
```

## OAuth 2.0 Authentication

```json
{
  "securityDefinitions": {
    "oauth2": {
      "type": "oauth2",
      "flow": "accessCode",
      "authorizationUrl": "https://auth.example.com/authorize",
      "tokenUrl": "https://auth.example.com/token",
      "scopes": {
        "read": "Read access",
        "write": "Write access"
      }
    }
  }
}
```

## Dynamic Values Extension

```json
{
  "x-ms-dynamic-values": {
    "operationId": "GetStatuses",
    "value-path": "id",
    "value-title": "name"
  }
}
```
