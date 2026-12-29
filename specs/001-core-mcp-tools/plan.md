# Implementation Plan: Core MCP Tool Suite

**Branch**: `001-core-mcp-tools` | **Date**: 2026-04-26 | **Spec**: [spec.md](spec.md)  
**Input**: Feature specification from `specs/001-core-mcp-tools/spec.md`

## Summary

Add six MCP tools to the existing MSSQL MCP Server (`MsSqlMcpServer`):
`list_approved_schemas`, `describe_schema`, `query_data`, `search_records`,
`summarize_table`, and `explain_query`. All tools are strictly read-only, enforce
schema scoping and hard query limits, apply server-side PII masking, resolve caller
role from the MCP auth context, and emit structured audit log entries on every
invocation — per the MCP Server Constitution v1.0.0.

The implementation extends the existing `McpToolDefinitions` + `MsSqlService`
pattern, adding dedicated services for query validation, PII masking, schema
validation, audit logging, and natural-language-to-SQL intent parsing.

> ⚠️ **Security finding (pre-existing):** `appsettings.json` contains hardcoded
> credentials (`User Id=pmi; Password=pmi777`). The username `pmi` is a restricted
> SQL username per policy. Connection strings MUST be moved to environment variables
> or a secrets manager before deployment. This is tracked as a blocking prerequisite
> in Phase 2 Foundational tasks.

## Technical Context

**Language/Version**: C# / .NET 10.0  
**Primary Dependencies**: ModelContextProtocol v1.2.0, Dapper v2.1.72,
  Microsoft.Data.SqlClient v7.0.0, Microsoft.Extensions.Hosting v10.0.0,
  Microsoft.Extensions.Configuration.Json v10.0.0  
**Storage**: SQL Server (Microsoft SQL Server, single database, connection via
  `IConfiguration` → `DefaultConnection`)  
**Testing**: xUnit (new test project `MsSqlMcpServer.Tests` to be added)  
**Target Platform**: Windows / Linux, .NET 10 console app, stdio MCP transport  
**Project Type**: MCP Server (console app, ModelContextProtocol SDK)  
**Performance Goals**: ≤500 rows per query response; ≤30 s query execution timeout;
  schema discovery calls ≤2 s  
**Constraints**: Read-only SQL only; parameterized queries mandatory; max 5 joins;
  max 3 concurrent queries per session; no raw PII in responses or logs  
**Scale/Scope**: Single SQL Server database; AI agent + developer consumers;
  6 new MCP tools added to 1 existing project

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Verify compliance with the MSSQL MCP Server Constitution (`.specify/memory/constitution.md`):

- [x] **Principle I — Read-Only**: All 6 tools are SELECT / metadata-only. No mutation
  or DDL keyword will execute; `QueryValidationService` enforces this before any
  database call. `explain_query` uses `SET SHOWPLAN_XML ON` with no data execution.
- [x] **Principle II — Schema Scoping**: `SchemaValidationService` enforces the
  approved-schema allowlist on every call. Hard limits (500 rows, 30 s timeout,
  5 joins, 3 concurrent) enforced in `QueryValidationService` and `MsSqlService`.
- [x] **Principle III — PII Protection**: `PiiMaskingService` middleware applied to
  all result sets before return. Field-name registry in `appsettings.json`. Unknown
  columns matching PII keywords default to masked.
- [x] **Principle IV — Access Control**: `CallerContext` resolved from MCP
  `ServerCallContext` / request headers on every tool call; role never accepted
  from request body.
- [x] **Principle V — Audit**: `AuditService` emits structured JSON log (SHA-256
  query hash, masking metadata, row count, block reason) on every tool invocation
  via `ILogger<AuditService>`.

> ⚠️ **Existing code violation (Principle I):** `MsSqlService.GetStoredProceduresAsync`
> queries `sys.procedures` directly, which is forbidden by the constitution. This
> method must be removed or replaced before the new tools ship. Tracked in Phase 2.

**Post-Phase 1 re-check:** ✅ All principles satisfied in design artifacts.

## Project Structure

### Documentation (this feature)

```text
specs/001-core-mcp-tools/
├── plan.md              # This file
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/           # Phase 1 output
│   ├── list_approved_schemas.md
│   ├── describe_schema.md
│   ├── query_data.md
│   ├── search_records.md
│   ├── summarize_table.md
│   └── explain_query.md
└── tasks.md             # Phase 2 output (/speckit.tasks — NOT created here)
```

### Source Code (repository root)

```text
MsSqlMcpServer/
├── Models/
│   ├── QueryRequest.cs
│   ├── QueryResult.cs
│   ├── SchemaInfo.cs
│   ├── TableInfo.cs
│   ├── ColumnInfo.cs
│   ├── AuditLogEntry.cs
│   └── CallerContext.cs
├── Services/
│   ├── MsSqlService.cs          # existing — extend with new query methods
│   ├── QueryValidationService.cs # new — keyword block, join count, limit enforcement
│   ├── SchemaValidationService.cs# new — approved-schema allowlist enforcement
│   ├── PiiMaskingService.cs      # new — field-name registry + masking rules
│   ├── AuditService.cs           # new — structured audit log emission
│   └── NlToSqlService.cs         # new — intent → parameterized SQL (search_records)
├── Tools/
│   └── McpToolDefinitions.cs     # existing — add 6 new [McpServerTool] methods
├── appsettings.json              # add AllowedSchemas[], PiiFieldRegistry{} sections
└── Program.cs                    # register new services in DI

MsSqlMcpServer.Tests/             # new test project (xUnit)
├── Services/
│   ├── QueryValidationServiceTests.cs
│   ├── PiiMaskingServiceTests.cs
│   ├── SchemaValidationServiceTests.cs
│   └── NlToSqlServiceTests.cs
└── Tools/
    └── McpToolDefinitionsTests.cs
```

**Structure Decision**: Single-project extension. All new code lives inside the
existing `MsSqlMcpServer` project under `Models/` and `Services/`. A new sibling
test project `MsSqlMcpServer.Tests` is added. No additional projects or layers are
introduced — complexity is minimized per YAGNI.

## Complexity Tracking

> No constitution violations requiring justification. All additions are additive
> services within the existing project structure.
