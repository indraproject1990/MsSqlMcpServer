# Research: Core MCP Tool Suite

**Feature**: `001-core-mcp-tools`  
**Date**: 2026-04-26  
**Status**: Complete — all NEEDS CLARIFICATION resolved

---

## 1. NL-to-SQL Strategy for `search_records`

**Decision**: Server-side rule-based intent parser (no external LLM API call).

**Rationale**: The spec explicitly states "server's own NL-to-SQL translation layer
to avoid sending schema metadata or user intent outside the server boundary."
Calling an external LLM would leak schema structure and user intent data outside
the trust boundary, violating the spirit of the constitution's data protection
principles. A rule-based parser is sufficient for the common filter patterns
the tool targets (equality, range, contains, null checks) and is fully auditable.

**Approach**: `NlToSqlService` parses intent strings using pattern matching
(regex + token recognition) to detect table name (from approved schema tables),
filter predicates (field = value, field > value, field LIKE %value%), and optional
ORDER BY. It always generates parameterized SQL — never string-concatenated SQL.
If intent is ambiguous (multiple tables match, no schema qualifier), the service
returns an `AmbiguousIntentResult` that the tool surfaces as a clarification
request to the caller — it never guesses and executes.

**Alternatives considered**:
- External LLM API (OpenAI, Azure OpenAI) — rejected: leaks schema metadata and
  user data outside trust boundary; introduces latency and external dependency.
- Full SQL parser (e.g., TSql Parser) — rejected: overcomplicated for the targeted
  filter-only use case; `search_records` is not a general query tool.

---

## 2. Testing Framework

**Decision**: xUnit v2, new project `MsSqlMcpServer.Tests`, referenced via
`ProjectReference` in the solution.

**Rationale**: xUnit is the industry-standard .NET unit testing framework, well
supported by `dotnet test`, GitHub Actions, and Visual Studio. The existing project
has no test project; adding one is minimal overhead.

**Approach**: Unit tests for all new services (`QueryValidationService`,
`PiiMaskingService`, `SchemaValidationService`, `NlToSqlService`, `AuditService`).
Integration tests for `McpToolDefinitions` methods use an in-memory SQLite database
or a localdb SQL Server instance via `Microsoft.Data.SqlClient` test fixtures.

**Alternatives considered**:
- NUnit — rejected: xUnit preferred for .NET modern projects; no existing
  preference established in the codebase.
- MSTest — rejected: more verbose; no advantage here.

---

## 3. PII Field Registry Storage

**Decision**: `appsettings.json` configuration section `PiiFieldRegistry`, loaded
via `IConfiguration` into a `PiiMaskingOptions` POCO at startup.

**Rationale**: The field registry needs to be configurable per deployment (different
databases may have different column naming conventions). Storing it in config
avoids hard-coding and allows operations teams to extend it without recompiling.

**Configuration shape**:
```json
{
  "PiiFieldRegistry": {
    "Redact": ["SSN", "TaxID", "NationalID", "Diagnosis", "Condition",
               "MedicalRecord", "Prescription", "LabResult", "TreatmentPlan",
               "Salary", "Compensation", "Bonus"],
    "MaskName": ["FirstName", "LastName", "FullName"],
    "MaskEmail": ["Email", "ContactEmail", "WorkEmail"],
    "MaskPhone": ["PhoneNumber", "Mobile", "Fax"],
    "MaskAccount": ["AccountNo", "BankAccount", "CardNumber"],
    "MaskDob": ["DateOfBirth", "DOB", "BirthDate"],
    "RoleGated": ["EmployeeID", "Department", "ManagerID"],
    "KeywordFallbackPatterns": ["name", "email", "phone", "ssn", "dob",
                                 "account", "health", "medical"]
  }
}
```

**Alternatives considered**:
- Database table for registry — rejected: creates a bootstrapping dependency (can't
  query registry before masking is initialized); also violates YAGNI.
- Hard-coded dictionary in service — rejected: not configurable per environment.

---

## 4. Audit Log Destination

**Decision**: Structured `ILogger<AuditService>` output with JSON log entries at
`Information` level, using the category `Audit.ToolInvocation`.

**Rationale**: The constitution requires logs to be "shipped to the centralized
SIEM within 60 seconds." The MCP server already uses
`Microsoft.Extensions.Hosting` with built-in logging. Structured logging via
`ILogger` allows operators to configure any log sink (Console, file, Application
Insights, Seq, Splunk forwarder) via `appsettings.json` log provider config
without code changes.

**Log structure**: `AuditService` calls `logger.LogInformation` with a structured
template and the `AuditLogEntry` model (JSON-serialized fields). Raw query text is
never passed; only SHA-256 of the normalized query string.

**Alternatives considered**:
- Direct file write — rejected: bypasses structured logging pipeline; harder to
  configure per environment.
- Custom SIEM SDK — rejected: YAGNI; operators configure the SIEM sink via logging
  provider, not application code.

---

## 5. Caller Identity & Role Resolution

**Decision**: Resolve caller identity from the MCP `RequestContext` / server
metadata supplied by the ModelContextProtocol SDK. For this stdio-transport
deployment, identity is passed as a structured header/metadata field in the MCP
request envelope. A `CallerContextService` extracts identity and maps it to a
`CallerRole` enum via a role map in `appsettings.json`.

**Rationale**: The constitution mandates "role MUST be resolved from the caller's
authenticated identity token — never from a request parameter." The MCP SDK's
`ServerCallContext` is the equivalent for stdio transport. If no identity can be
resolved, the call is denied.

**Configuration shape** (`appsettings.json`):
```json
{
  "RoleMap": {
    "ai-agent": "AIAgent",
    "developer": "Developer",
    "dba": "DBA"
  }
}
```

**Alternatives considered**:
- Accept role as a tool parameter — rejected: explicitly forbidden by constitution
  Principle IV.
- Hard-code identity per server instance — rejected: not multi-tenant capable.

---

## 6. `explain_query` Implementation

**Decision**: Use `SET SHOWPLAN_XML ON` / `SET SHOWPLAN_XML OFF` bracketed around
the query on a separate connection; parse the XML plan into a readable text
summary. Zero data rows are returned.

**Rationale**: SQL Server's native `SET SHOWPLAN_XML ON` returns the estimated
execution plan without executing the query. It is available on all SQL Server
editions and does not require elevated permissions beyond `SHOWPLAN` permission
on the target objects.

**Implementation detail**: The query is validated for forbidden keywords and schema
scope first (same pipeline as `query_data`). The plan XML is summarized into
structured text (operator names, estimated rows, index names) rather than returned
as raw XML to avoid leaking schema internals.

**Alternatives considered**:
- `SET STATISTICS XML ON` — rejected: this executes the query; violates
  "show query plan without executing."
- `sys.dm_exec_query_plan` — rejected: requires `sys.*` access, forbidden by
  constitution Principle I.

---

## 7. `describe_schema` — Metadata Source

**Decision**: Query `INFORMATION_SCHEMA.COLUMNS` filtered to approved schemas via
the schema allowlist. Column list returns: `TABLE_SCHEMA`, `TABLE_NAME`,
`COLUMN_NAME`, `DATA_TYPE`, `IS_NULLABLE`.

**Rationale**: The constitution permits schema introspection "on approved schemas
only" and allows `INFORMATION_SCHEMA` via approved views. Filtering by `TABLE_SCHEMA`
in the allowlist ensures no out-of-scope metadata is returned. Raw `sys.*` is not
used. The query is parameterized (`@schemaName`).

**Constitution alignment**: The existing `GetTablesAsync` (uses `INFORMATION_SCHEMA.TABLES`)
is safe. `GetStoredProceduresAsync` (uses `sys.procedures`) is **non-compliant** and
will be removed.

---

## 8. Credential Security (Pre-existing Issue)

**Finding**: `appsettings.json` contains plaintext credentials:
`User Id=pmi; Password=pmi777`. The username `pmi` is a restricted SQL username
per policy (no executable SQL may be generated against it).

**Resolution required before deployment**:
1. Move connection string to environment variable `ConnectionStrings__DefaultConnection`
   or a secrets manager (Azure Key Vault / AWS Secrets Manager).
2. Remove plaintext credentials from `appsettings.json` and `appsettings.Development.json`.
3. Use a non-restricted SQL login (not `pmi` or `sa`) for the MCP server's
   database connection in all environments.

This is a **blocking prerequisite** — the server must not be deployed with
hardcoded restricted credentials.
