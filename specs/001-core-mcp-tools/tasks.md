---
description: "Task list for Core MCP Tool Suite"
---

# Tasks: Core MCP Tool Suite

**Input**: Design documents from `specs/001-core-mcp-tools/`
**Branch**: `001-core-mcp-tools`

## Format: `[ID] [P?] [Story?] Description`

- **[P]**: Can run in parallel (different files, no dependencies on incomplete tasks)
- **[Story]**: Which user story this task belongs to (US1–US5)
- Exact file paths included in all descriptions

---

## Phase 1: Setup

**Purpose**: Project initialization and test project scaffolding.

- [X] T001 Create `MsSqlMcpServer.Tests` xUnit project and add `ProjectReference` to `MsSqlMcpServer` in `MsSqlMcpServer.slnx`
- [X] T002 [P] Add xUnit, xUnit.runner.visualstudio, and coverlet.collector NuGet packages to `MsSqlMcpServer.Tests/MsSqlMcpServer.Tests.csproj`
- [X] T003 [P] Create empty folder structure `MsSqlMcpServer/Models/` and `MsSqlMcpServer.Tests/Services/` and `MsSqlMcpServer.Tests/Tools/`

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Core infrastructure all six tools depend on. Must be complete before any user story work begins.

**⚠️ CRITICAL**: No user story work can begin until this phase is complete.

- [X] T004 Remove `MsSqlService.GetStoredProceduresAsync()` and its `[McpServerTool]` registration in `MsSqlMcpServer/Tools/McpToolDefinitions.cs` — this method queries `sys.procedures`, which is forbidden by Constitution Principle I
- [X] T005 Remove hardcoded credentials from `MsSqlMcpServer/appsettings.json` and `MsSqlMcpServer/appsettings.Development.json`; replace `DefaultConnection` value with empty string and add a comment directing operators to set `ConnectionStrings__DefaultConnection` via environment variable
- [X] T006 Add `AllowedSchemas`, `QueryLimits`, `PiiFieldRegistry`, and `RoleMap` configuration sections to `MsSqlMcpServer/appsettings.json` per the schema defined in `specs/001-core-mcp-tools/data-model.md` → Configuration Schema
- [X] T007 Create `MsSqlMcpServer/Models/CallerContext.cs` — `CallerContext` record and `CallerRole` enum (`AIAgent`, `Developer`, `QAAnalyst`, `DBAAdmin`) per data-model.md
- [X] T008 [P] Create `MsSqlMcpServer/Models/QueryRequest.cs` — `QueryRequest` record with `Sql`, `Parameters`, `SchemaName` per data-model.md
- [X] T009 [P] Create `MsSqlMcpServer/Models/QueryResult.cs` — `QueryResult` record with `Rows`, `RowCount`, `MaskingApplied`, `MaskedFields`, `MaskingNote` per data-model.md
- [X] T010 [P] Create `MsSqlMcpServer/Models/AuditLogEntry.cs` — `AuditLogEntry` record with all fields from data-model.md (TimestampUtc, CallerIdentity, CallerRole, ToolName, QueryHash, SchemaTargeted, RowCountReturned, MaskingApplied, PiiFieldsMasked, DurationMs, QueryBlocked, BlockReason)
- [X] T011 [P] Create `MsSqlMcpServer/Models/SchemaInfo.cs`, `TableInfo.cs`, `ColumnInfo.cs`, `SummaryResult.cs`, `ColumnStat.cs`, `QueryPlan.cs`, `QueryPlanStep.cs`, `SearchIntent.cs` per data-model.md
- [X] T012 Create `MsSqlMcpServer/Services/SchemaValidationService.cs` — reads `AllowedSchemas[role]` from `IConfiguration`; exposes `IsApproved(string schemaName, CallerRole role) → bool` and `GetAllowed(CallerRole role) → IReadOnlyList<string>`
- [X] T013 Create `MsSqlMcpServer/Services/QueryValidationService.cs` — validates `QueryRequest.Sql` for forbidden keywords (`INSERT`,`UPDATE`,`DELETE`,`MERGE`,`DROP`,`ALTER`,`CREATE`,`TRUNCATE`,`GRANT`,`REVOKE`,`EXEC`,`xp_`,`sp_`), join count (> 5), and unbounded `SELECT *` on PII tables; returns `ValidationResult` (IsValid, BlockReason)
- [X] T014 Create `MsSqlMcpServer/Services/PiiMaskingService.cs` — loads `PiiFieldRegistry` from `IConfiguration`; exposes `IsPiiField(string columnName) → PiiCategory`, `Mask(IEnumerable<dynamic> rows) → MaskingResult`, and `IsPiiSuppressedForSchema(string columnName) → bool`; implements all masking rules from Constitution Principle III
- [X] T015 Create `MsSqlMcpServer/Services/AuditService.cs` — accepts `ILogger<AuditService>`; exposes `LogInvocation(AuditLogEntry entry)` which serializes entry as structured JSON log at Information level under category `Audit.ToolInvocation`; SHA-256 query hashing via `System.Security.Cryptography.SHA256`
- [X] T016 Create `MsSqlMcpServer/Services/CallerContextService.cs` — resolves `CallerContext` from MCP `IMcpServer` / `RequestContext`; reads `RoleMap` from `IConfiguration`; returns `CallerContext` or throws `UnauthorizedAccessException` if identity cannot be resolved
- [X] T017 Register `SchemaValidationService`, `QueryValidationService`, `PiiMaskingService`, `AuditService`, `CallerContextService` as scoped services in `MsSqlMcpServer/Program.cs`; bind `PiiFieldRegistry` and `QueryLimits` to typed options POCOs via `builder.Services.Configure<>()`
- [X] T018 Extend `MsSqlMcpServer/Services/MsSqlService.cs` — add `ExecuteQueryAsync(QueryRequest request, int timeoutSeconds, CancellationToken ct) → Task<IEnumerable<dynamic>>` using Dapper `DynamicParameters` and `CommandTimeout`; add `GetSchemaColumnsAsync(string schemaName) → Task<IEnumerable<ColumnInfo>>` querying `INFORMATION_SCHEMA.COLUMNS`; add `GetSummaryAsync(string schemaName, string tableName) → Task<SummaryResult>`; add `GetQueryPlanAsync(QueryRequest request) → Task<QueryPlan>` using `SET SHOWPLAN_XML ON`

**Checkpoint**: Foundation ready — all six user story phases can now proceed.

---

## Phase 3: User Story 1 — Schema Discovery (P1) 🎯 MVP

**Goal**: `list_approved_schemas` and `describe_schema` tools are callable and return role-scoped, PII-annotated schema metadata.

**Independent Test**: Call `list_approved_schemas` (no args) → receive schema list. Call `describe_schema` with a valid schema → receive table/column list with PII columns marked. Call with invalid schema → receive sanitized error. Call unauthenticated → receive auth error.

- [X] T019 [US1] Implement `list_approved_schemas` tool method in `MsSqlMcpServer/Tools/McpToolDefinitions.cs` — resolves `CallerContext`, calls `SchemaValidationService.GetAllowed(role)`, emits audit log via `AuditService`, returns `SchemaInfo`; per contract `specs/001-core-mcp-tools/contracts/list_approved_schemas.md`
- [X] T020 [US1] Implement `describe_schema` tool method in `MsSqlMcpServer/Tools/McpToolDefinitions.cs` — resolves `CallerContext`, validates schema via `SchemaValidationService`, calls `MsSqlService.GetSchemaColumnsAsync()`, applies `PiiMaskingService.IsPiiField()` to suppress data types for PII columns, emits audit log, returns `TableInfo`; per contract `specs/001-core-mcp-tools/contracts/describe_schema.md`
- [X] T021 [P] [US1] Write `MsSqlMcpServer.Tests/Services/SchemaValidationServiceTests.cs` — tests for: approved schema returns true, unapproved schema returns false, DBAAdmin role gets all schemas, AIAgent role gets restricted list, unknown role defaults to AIAgent
- [X] T022 [P] [US1] Write `MsSqlMcpServer.Tests/Tools/McpToolDefinitionsTests.cs` (US1 section) — tests for: `list_approved_schemas` returns correct schemas per role; `describe_schema` returns columns with PII suppressed; out-of-scope schema returns sanitized error; unauthenticated call returns auth error

---

## Phase 4: User Story 2 — Direct Data Query (P2)

**Goal**: `query_data` tool executes parameterized SELECT queries with full guardrail enforcement and PII masking.

**Independent Test**: Submit valid parameterized SELECT → receive ≤500 masked rows. Submit mutation keyword → receive forbidden-operation error. Submit query exceeding 500-row limit → receive row-limit error. Submit out-of-scope schema → receive sanitized error. Submit query with >5 joins → receive forbidden-operation error.

- [X] T023 [US2] Implement `query_data` tool method in `MsSqlMcpServer/Tools/McpToolDefinitions.cs` — resolves `CallerContext`, validates schema, validates SQL via `QueryValidationService`, acquires concurrency slot (SemaphoreSlim per session, max 3), calls `MsSqlService.ExecuteQueryAsync()`, enforces 500-row cap, applies `PiiMaskingService.Mask()`, emits audit log, returns `QueryResult`; per contract `specs/001-core-mcp-tools/contracts/query_data.md`
- [X] T024 [P] [US2] Write `MsSqlMcpServer.Tests/Services/QueryValidationServiceTests.cs` — tests for: SELECT passes, INSERT blocked, UPDATE blocked, DELETE blocked, DROP blocked, MERGE blocked, EXEC blocked, xp_ blocked, >5 JOIN blocked, SELECT * on PII table blocked, parameterized SELECT with 3 joins passes
- [X] T025 [P] [US2] Write `MsSqlMcpServer.Tests/Services/PiiMaskingServiceTests.cs` — tests for: FirstName → initials, Email → masked, SSN → [REDACTED], DateOfBirth → year only, AccountNo → last 4, unknown column matching "name" keyword → masked by default, non-PII column passes through unmasked
- [X] T026 [P] [US2] Add `query_data` tests to `MsSqlMcpServer.Tests/Tools/McpToolDefinitionsTests.cs` — end-to-end: valid SELECT returns masked rows; forbidden keyword blocked before DB call; row limit returns error and no data; schema out-of-scope blocked

---

## Phase 5: User Story 3 — Natural Language Record Search (P3)

**Goal**: `search_records` translates plain-English intent into a parameterized SELECT, executes it through the full guardrail pipeline, and returns masked results. Ambiguous intent returns a clarification prompt.

**Independent Test**: Submit unambiguous NL intent → receive matching masked rows. Submit ambiguous intent (matches multiple tables) → receive clarification prompt with no query executed. Submit mutation intent → receive forbidden-operation error.

- [X] T027 [US3] Create `MsSqlMcpServer/Services/NlToSqlService.cs` — pattern-based intent parser: extracts schema/table reference, filter predicates (equality, range, contains, null), optional ORDER BY; generates parameterized SQL with `DynamicParameters`; returns `TranslationResult` (Success: `QueryRequest`) or `AmbiguousIntentResult` (clarification message); never generates mutation SQL; per research.md §1
- [X] T028 [US3] Implement `search_records` tool method in `MsSqlMcpServer/Tools/McpToolDefinitions.cs` — resolves `CallerContext`, passes `SearchIntent` to `NlToSqlService.Translate()`; if ambiguous returns `clarification_needed` response; if mutation intent detected returns forbidden-operation error; else runs full `query_data` pipeline; emits audit log; per contract `specs/001-core-mcp-tools/contracts/search_records.md`
- [X] T029 [P] [US3] Write `MsSqlMcpServer.Tests/Services/NlToSqlServiceTests.cs` — tests for: equality filter generates correct parameterized WHERE clause, range filter (greater than) generates correct predicate, ambiguous table name returns AmbiguousIntentResult, mutation intent ("delete...") returns blocked result, schema hint narrows resolution, no matching table returns clarification

---

## Phase 6: User Story 4 — Table Aggregation Summary (P4)

**Goal**: `summarize_table` returns column-level aggregate statistics with zero row-level data. PII columns yield only a suppression marker.

**Independent Test**: Call `summarize_table` on an approved table → receive `total_row_count` and per-column stats with PII columns showing `is_pii: true` and null stats. Call on out-of-scope schema → receive sanitized error.

- [X] T030 [US4] Implement `summarize_table` tool method in `MsSqlMcpServer/Tools/McpToolDefinitions.cs` — resolves `CallerContext`, validates schema, validates table exists in approved schema, calls `MsSqlService.GetSummaryAsync()`, applies PII column suppression (PII columns get null stats), emits audit log, returns `SummaryResult`; per contract `specs/001-core-mcp-tools/contracts/summarize_table.md`
- [X] T031 [P] [US4] Add `summarize_table` tests to `MsSqlMcpServer.Tests/Tools/McpToolDefinitionsTests.cs` — tests for: returns total_row_count; PII columns have null stats and is_pii=true; non-PII columns have populated stats; out-of-scope schema returns sanitized error; unknown table returns sanitized error

---

## Phase 7: User Story 5 — Query Plan Inspection (P5)

**Goal**: `explain_query` returns the SQL Server estimated execution plan with zero data rows. All query validation rules (keyword block, schema scope) apply.

**Independent Test**: Submit valid SELECT to `explain_query` → receive plan steps with operator names and estimated rows, zero data rows. Submit mutation keyword → receive forbidden-operation error. Submit out-of-scope schema → receive sanitized error.

- [X] T032 [US5] Implement `explain_query` tool method in `MsSqlMcpServer/Tools/McpToolDefinitions.cs` — resolves `CallerContext`, validates schema, validates SQL via `QueryValidationService`, calls `MsSqlService.GetQueryPlanAsync()` (uses `SET SHOWPLAN_XML ON`; parses `<RelOp>` elements into `QueryPlanStep` list; discards raw XML), emits audit log with `RowCountReturned = 0`, returns `QueryPlan`; per contract `specs/001-core-mcp-tools/contracts/explain_query.md`
- [X] T033 [P] [US5] Add `explain_query` tests to `MsSqlMcpServer.Tests/Tools/McpToolDefinitionsTests.cs` — tests for: returns plan steps; returns zero data rows; mutation keyword blocked before SHOWPLAN call; out-of-scope schema blocked; SHOWPLAN permission error returns sanitized error

---

## Phase 8: Polish & Cross-Cutting Concerns

**Purpose**: Error handling hardening, audit anomaly alerts, constitution startup trace.

- [X] T034 Add global exception handler middleware/wrapper in `MsSqlMcpServer/Tools/McpToolDefinitions.cs` — catch all unhandled exceptions in tool methods; log internally via `ILogger`; return sanitized `"Query could not be completed. Contact your administrator."` message; ensure no `SqlException` details, stack traces, table names, or schema names leak
- [X] T035 [P] Add `AuditService` anomaly alert logging — emit `LogWarning` when: `RowCountReturned > 100`; emit `LogWarning` when `QueryBlocked = true`; emit `LogError` when same `QueryHash` seen > 50 times per minute (implement simple in-memory sliding window counter in `AuditService`)
- [X] T036 [P] Emit constitution version in server startup trace in `MsSqlMcpServer/Program.cs` — log `"MCP Server Constitution v1.0.0 loaded"` at `Information` level during `IHostApplicationLifetime.ApplicationStarted`
- [X] T037 [P] Add `MsSqlMcpServer.Tests/Services/AuditServiceTests.cs` — tests for: LogInvocation emits correct JSON fields; QueryHash is SHA-256 and not raw SQL; PII values absent from log output; blocked call sets QueryBlocked=true and BlockReason

---

## Dependencies (Story Completion Order)

```
Phase 1 (Setup)
    └─▶ Phase 2 (Foundation) — MUST be 100% complete before any story work
              ├─▶ Phase 3 (US1 — Schema Discovery) 🎯 MVP — independently testable
              │       └─▶ Phase 4 (US2 — query_data) — depends on US1 guardrails
              │                   └─▶ Phase 5 (US3 — search_records) — depends on US2 pipeline
              │                           └─▶ Phase 6 (US4 — summarize_table) — depends on US2 pipeline
              │                                       └─▶ Phase 7 (US5 — explain_query) — depends on US2 validation
              └─▶ Phase 8 (Polish) — can begin after Phase 3; completes alongside US3–US5
```

**Parallel execution within a phase**: Tasks marked `[P]` within the same phase
(T008/T009/T010/T011, T021/T022, T024/T025/T026, T029, T031, T033, T035/T036/T037)
can be worked simultaneously since they target different files.

---

## Implementation Strategy

**MVP scope**: Complete Phases 1–3 (T001–T022) to deliver a working `list_approved_schemas`
+ `describe_schema` with the full foundation in place. This is independently testable
and demonstrates the entire guardrail pipeline (auth, schema scoping, PII annotation,
audit) before any data is returned.

**Increment 1** (after MVP): Phase 4 — `query_data` (T023–T026)  
**Increment 2**: Phase 5 — `search_records` (T027–T029)  
**Increment 3**: Phase 6 — `summarize_table` (T030–T031)  
**Increment 4**: Phase 7 — `explain_query` (T032–T033)  
**Final**: Phase 8 — Polish (T034–T037)
