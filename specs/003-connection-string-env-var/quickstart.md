# Quickstart: Connection String from Environment Variable

**Feature**: `003-connection-string-env-var`  
**Date**: 2026-04-27

---

## What Changed

The MCP server no longer stores SQL Server credentials in `appsettings.json`. The connection string **must** be supplied via the `ConnectionStrings__DefaultConnection` environment variable. If it is missing, the server exits immediately with a clear error.

---

## Setting Up Locally

### Option 1: PowerShell (per-session)

```powershell
$env:ConnectionStrings__DefaultConnection = "Server=<host>;Database=<db>;User Id=<user>;Password=<pass>;TrustServerCertificate=True;"
dotnet run --project MsSqlMcpServer
```

### Option 2: VS Code launch profile (recommended for dev)

Edit `MsSqlMcpServer/Properties/launchSettings.json` and add to your profile's `environmentVariables`:

```json
"environmentVariables": {
  "ConnectionStrings__DefaultConnection": "Server=<host>;Database=<db>;User Id=<user>;Password=<pass>;TrustServerCertificate=True;"
}
```

> **Security**: `launchSettings.json` is typically committed. If it will contain real credentials, add it (or the containing folder) to `.gitignore`.

### Option 3: appsettings.Development.json (local only)

Add to `MsSqlMcpServer/appsettings.Development.json` (ensure this file is in `.gitignore`):

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=<host>;Database=<db>;User Id=<user>;Password=<pass>;TrustServerCertificate=True;"
  }
}
```

> `appsettings.Development.json` is loaded when `ASPNETCORE_ENVIRONMENT=Development` / `DOTNET_ENVIRONMENT=Development`.

---

## Setting Up in CI / Production

Set the environment variable in your deployment pipeline before starting the server:

**Octopus Deploy / GitHub Actions example**:
```yaml
env:
  ConnectionStrings__DefaultConnection: ${{ secrets.DB_CONNECTION_STRING }}
```

**Docker / docker-compose example**:
```yaml
environment:
  - ConnectionStrings__DefaultConnection=Server=<host>;Database=<db>;...
```

---

## Verifying the Configuration

Start the server. If the connection string is missing you will see:

```
FATAL: Connection string is not configured. Set the 'ConnectionStrings__DefaultConnection' environment variable.
```

If it is configured correctly, the server will log:

```
info: Program[0]
      MCP Server Constitution v1.0.0 loaded
```

---

## Running Tests

```powershell
dotnet test MsSqlMcpServer.Tests
```

All existing tests continue to pass. The new startup-validation test verifies the guard fires when the connection string is absent.
