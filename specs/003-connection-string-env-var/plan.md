# Implementation Plan: Connection String from Environment Variable

**Branch**: `003-connection-string-env-var` | **Date**: 2026-04-27 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/003-connection-string-env-var/spec.md`

## Summary

Remove hardcoded SQL Server credentials from `appsettings.json` and ensure the connection string is resolved exclusively from the `ConnectionStrings__DefaultConnection` environment variable (via .NET's built-in `AddEnvironmentVariables()` configuration provider, already present in `Program.cs`). Add a startup validation guard so the application fails fast with a descriptive error if no connection string is configured.

## Technical Context

**Language/Version**: C# / .NET 10  
**Primary Dependencies**: Microsoft.Extensions.Configuration, Microsoft.Data.SqlClient, Dapper, ModelContextProtocol (MCP SDK)  
**Storage**: SQL Server (read-only, no schema changes)  
**Testing**: xUnit (`MsSqlMcpServer.Tests` project)  
**Target Platform**: Windows / Linux server (stdio MCP transport)  
**Project Type**: MCP server (background service / CLI host)  
**Performance Goals**: N/A — configuration-only change  
**Constraints**: Must not break existing tool behaviour; no new NuGet packages required  
**Scale/Scope**: Single-service change; affects `Program.cs` and `appsettings.json` only

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Verify compliance with the MSSQL MCP Server Constitution (`MsSqlMcpServer/mcp-server-constitution.md`):

- [x] **Principle I — Read-Only**: Feature introduces no `INSERT`, `UPDATE`, `DELETE`, `MERGE`, `DROP`, `ALTER`, `CREATE`, `TRUNCATE`, `GRANT`, `REVOKE`, `xp_*`, or dynamic SQL. *(Configuration-only change; no new SQL.)*
- [x] **Principle II — Schema Scoping**: All queries target only approved schemas; hard limits (500 rows, 30 s timeout, 5 joins, 3 concurrent) are enforced. *(No new queries introduced.)*
- [x] **Principle III — PII Protection**: PII masking middleware applied server-side; `[REDACTED]` fields never returned raw. *(No change to query execution or result pipeline.)*
- [x] **Principle IV — Access Control**: Role resolved from auth token only; no session elevation. *(No change to access control.)*
- [x] **Principle V — Audit**: Every tool invocation emits a structured audit log. *(No change to audit pipeline.)*

**Constitution Gate: PASS** — This feature is a configuration wiring change only. No SQL, no data pipeline, no role changes.

## Project Structure

### Documentation (this feature)

```text
specs/003-connection-string-env-var/
├── plan.md              # This file (/speckit.plan command output)
├── research.md          # Phase 0 output (/speckit.plan command)
├── data-model.md        # Phase 1 output (/speckit.plan command)
├── quickstart.md        # Phase 1 output (/speckit.plan command)
└── tasks.md             # Phase 2 output (/speckit.tasks command)
```

### Source Code (files changed by this feature)

```text
MsSqlMcpServer/
├── appsettings.json          # Remove real credentials; replace with placeholder
├── Program.cs                # Add startup validation guard for missing connection string
└── Services/
    └── MsSqlService.cs       # No change required (already reads via IConfiguration)

MsSqlMcpServer.Tests/
└── Services/
    └── (new) ConfigurationTests.cs   # Tests for startup validation guard
```

**Structure Decision**: Single project, minimal change. Only `appsettings.json` and `Program.cs` require modification. `MsSqlService.cs` is untouched because it already resolves the connection string via `IConfiguration.GetConnectionString("DefaultConnection")` — the environment variable override is handled transparently by the configuration pipeline.
