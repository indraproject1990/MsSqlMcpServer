# Quickstart: Core MCP Tool Suite

**Feature**: `001-core-mcp-tools`  
**Date**: 2026-04-26

---

## Prerequisites

- .NET 10 SDK installed
- SQL Server instance accessible (not `pmi`/`sa` credentials — see security note below)
- MCP client (e.g., VS Code with GitHub Copilot, Claude Desktop, or any MCP-compatible agent)

---

## ⚠️ Security: Credential Setup (Required Before Running)

The default `appsettings.json` **must not be used as-is** — it contains hardcoded
credentials for the restricted `pmi` user. Before running, set the connection string
via environment variable:

```powershell
# PowerShell (Windows)
$env:ConnectionStrings__DefaultConnection = "Server=<host>;Database=<db>;User Id=<non-restricted-user>;Password=<password>;TrustServerCertificate=True;"
```

```bash
# bash (Linux/macOS)
export ConnectionStrings__DefaultConnection="Server=<host>;Database=<db>;User Id=<non-restricted-user>;Password=<password>;TrustServerCertificate=True;"
```

Remove or blank out `appsettings.json` → `ConnectionStrings.DefaultConnection` before
committing to version control.

---

## Configuration

Edit `MsSqlMcpServer/appsettings.json` to configure the approved schemas, PII
registry, and role map for your environment:

```json
{
  "AllowedSchemas": {
    "AIAgent":    ["your_schema"],
    "Developer":  ["your_schema", "staging_schema"],
    "QAAnalyst":  ["your_schema"],
    "DBAAdmin":   ["*"]
  },
  "QueryLimits": {
    "MaxRows": 500,
    "TimeoutSeconds": 30,
    "MaxJoins": 5,
    "MaxConcurrentQueriesPerSession": 3
  },
  "PiiFieldRegistry": {
    "Redact":   ["SSN","TaxID","Salary"],
    "MaskName": ["FirstName","LastName"],
    "MaskEmail":["Email"],
    "MaskPhone":["PhoneNumber"],
    "MaskAccount": ["AccountNo"],
    "MaskDob":  ["DateOfBirth"],
    "RoleGated":["EmployeeID"],
    "KeywordFallbackPatterns": ["name","email","ssn","dob","account"]
  },
  "RoleMap": {
    "ai-agent":  "AIAgent",
    "developer": "Developer"
  }
}
```

---

## Build and Run

```powershell
cd MsSqlMcpServer
dotnet build
dotnet run
```

The server runs on stdio transport — it listens on stdin/stdout for MCP protocol
messages. Connect your MCP client to it via process launch configuration.

---

## Connect with VS Code / GitHub Copilot

Add to your MCP client configuration (e.g., `.vscode/mcp.json`):

```json
{
  "servers": {
    "mssql-mcp": {
      "type": "stdio",
      "command": "dotnet",
      "args": ["run", "--project", "MsSqlMcpServer/MsSqlMcpServer.csproj"]
    }
  }
}
```

---

## Tool Usage Examples

### 1. Discover available schemas

```
Tool: list_approved_schemas
Args: (none)
```

### 2. Inspect a schema

```
Tool: describe_schema
Args: { "schema_name": "retail" }
```

### 3. Query data (parameterized)

```
Tool: query_data
Args: {
  "schema_name": "retail",
  "sql": "SELECT CustomerID, Region FROM retail.Customers WHERE Region = @r ORDER BY CustomerID OFFSET 0 FETCH NEXT 20 ROWS ONLY",
  "parameters": { "r": "Northeast" }
}
```

### 4. Natural-language search

```
Tool: search_records
Args: { "intent": "find customers in retail where region is Northeast" }
```

### 5. Table statistics

```
Tool: summarize_table
Args: { "schema_name": "retail", "table_name": "Customers" }
```

### 6. Query plan inspection

```
Tool: explain_query
Args: {
  "schema_name": "retail",
  "sql": "SELECT CustomerID, Region FROM retail.Customers WHERE Region = @r",
  "parameters": { "r": "Northeast" }
}
```

---

## Run Tests

```powershell
cd MsSqlMcpServer.Tests
dotnet test
```

---

## Troubleshooting

| Symptom | Fix |
|---|---|
| `"Access denied. Please verify your credentials."` | MCP client is not passing identity metadata; check client configuration. |
| `"Query could not be completed. Contact your administrator."` | Schema not in `AllowedSchemas` for your role, or unexpected server error — check logs. |
| `"This operation is not permitted on this server."` | Query contains a forbidden keyword or exceeds join/row limits. |
| `"The request took too long. Please refine your query."` | Query exceeded 30 s timeout; add WHERE clause or narrow the result set. |
| Connection string error at startup | Set `ConnectionStrings__DefaultConnection` environment variable. |
