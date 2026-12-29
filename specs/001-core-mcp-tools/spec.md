# Feature Specification: Core MCP Tool Suite

**Feature Branch**: `001-core-mcp-tools`  
**Created**: 2026-04-26  
**Status**: Draft  
**Input**: User description: "Add the following features: query_data — Execute approved SELECT queries, describe_schema — List approved tables/columns, search_records — NL-driven filtered lookups, summarize_table — Aggregate stats on a table, explain_query — Show query plan without executing, list_approved_schemas — Discovery tool for agents"

---

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Schema Discovery (Priority: P1)

An AI agent connecting to the MCP server for the first time needs to understand
what data is accessible before formulating any queries. The agent invokes
`list_approved_schemas` to receive the full list of schemas it may query, then
calls `describe_schema` on a chosen schema to inspect available tables and their
columns.

**Why this priority**: Without schema discovery, agents cannot construct valid
queries for any other tool. This story is the gateway to all subsequent stories
and delivers immediate, standalone value as a read-only discovery surface.

**Independent Test**: Connect an agent to the MCP server, call
`list_approved_schemas` with no arguments, receive a non-empty list of approved
schema names, then call `describe_schema` on one schema and receive a structured
list of its tables and columns.

**Acceptance Scenarios**:

1. **Given** the MCP server is running and the caller is authenticated, **When**
   the agent calls `list_approved_schemas`, **Then** it receives a list of one or
   more schema names the caller's role is permitted to access.
2. **Given** a valid approved schema name, **When** the agent calls
   `describe_schema` with that schema name, **Then** it receives a structured list
   of table names and their column names and data types.
3. **Given** a schema name that is not in the approved list, **When** the agent
   calls `describe_schema`, **Then** it receives the standard out-of-scope error
   message and no schema details are disclosed.
4. **Given** the caller is unauthenticated, **When** any discovery tool is called,
   **Then** the server returns the standard authentication failure message.

---

### User Story 2 - Direct Data Query (Priority: P2)

A developer or AI agent needs to retrieve specific records from an approved table.
They invoke `query_data` with a parameterized SELECT statement scoped to an
approved schema. The server validates the query, enforces safety limits, applies
PII masking, and returns the result set.

**Why this priority**: Direct querying is the core read capability of the server.
It is the highest-value tool for data consumers once schema discovery (P1) is
complete.

**Independent Test**: Submit a valid parameterized SELECT query against an
approved schema table. Receive up to 500 rows with PII fields masked, within 30
seconds.

**Acceptance Scenarios**:

1. **Given** a valid parameterized SELECT targeting an approved schema, **When**
   `query_data` is called, **Then** the server returns the result set with all PII
   fields masked and a note declaring masking was applied.
2. **Given** a query that would return more than 500 rows, **When** `query_data`
   is called, **Then** the server returns the standard row-limit-exceeded error
   and no data.
3. **Given** a query containing `INSERT`, `UPDATE`, `DELETE`, `DROP`, or any
   other non-SELECT keyword, **When** `query_data` is called, **Then** the server
   rejects the request with the standard forbidden-operation message.
4. **Given** a query that exceeds the 30-second timeout, **When** `query_data` is
   called, **Then** the server cancels execution and returns the standard timeout
   message.
5. **Given** a query targeting a schema outside the approved list, **When**
   `query_data` is called, **Then** the server rejects the request and returns
   the standard out-of-scope schema message.
6. **Given** a query that exceeds 5 joins, **When** `query_data` is called,
   **Then** the server rejects the query before execution.

---

### User Story 3 - Natural Language Record Search (Priority: P3)

An AI agent receives a plain-English search request from a user (e.g., "find all
customers in the retail schema where the region is Northeast"). The agent invokes
`search_records`, passing the intent in natural language. The server translates the
intent into a safe, parameterized SELECT, executes it under all existing
guardrails, and returns masked results.

**Why this priority**: Provides the highest accessibility for non-technical
consumers while still enforcing all safety rules. Depends on `describe_schema`
(P1) and `query_data` (P2) guardrail infrastructure being in place.

**Independent Test**: Submit a natural-language search intent against a known
approved table, receive a result set that matches the intent, with PII masked and
no raw SQL exposed to the caller.

**Acceptance Scenarios**:

1. **Given** a natural-language intent that maps unambiguously to an approved
   table and filter, **When** `search_records` is called, **Then** the server
   returns a matching filtered result set with PII masked.
2. **Given** an intent that cannot be resolved to an approved table or schema,
   **When** `search_records` is called, **Then** the server returns a clarification
   request rather than guessing and executing a risky query.
3. **Given** an intent that would require a mutation operation to fulfill, **When**
   `search_records` is called, **Then** the server rejects the request with the
   standard forbidden-operation message.
4. **Given** the derived query would exceed any hard limit (rows, timeout, joins),
   **When** `search_records` is called, **Then** the same limit enforcement
   messages as `query_data` are returned.

---

### User Story 4 - Table Aggregation Summary (Priority: P4)

An analyst or AI agent needs a statistical overview of a table (row count, min,
max, average, null counts by column) without retrieving raw records. They invoke
`summarize_table` with a table reference. The server returns aggregate stats with
no row-level data exposed.

**Why this priority**: Valuable for data exploration and auditing without
exposing individual records. Lower priority because it is a convenience wrapper
over `query_data` capability.

**Independent Test**: Call `summarize_table` on an approved table; receive column-
level aggregate statistics (row count, distinct values, null count, min/max for
numeric columns) with no individual rows returned.

**Acceptance Scenarios**:

1. **Given** an approved table reference, **When** `summarize_table` is called,
   **Then** the server returns column-level aggregate statistics and no row-level
   data.
2. **Given** a table in an out-of-scope schema, **When** `summarize_table` is
   called, **Then** the standard out-of-scope schema error is returned.
3. **Given** the table has PII columns, **When** `summarize_table` returns
   statistics, **Then** statistics for PII columns are either suppressed or
   limited to safe aggregates (e.g., row count only — no min/max on name fields).

---

### User Story 5 - Query Plan Inspection (Priority: P5)

A developer or AI agent wants to understand how a query will execute — checking
index usage, join order, and estimated cost — without actually retrieving data.
They invoke `explain_query`, which returns the query execution plan with no data
rows returned.

**Why this priority**: Developer productivity and query optimization aid. No data
is returned, so risk is lowest. Depends on `query_data` validation infrastructure.

**Independent Test**: Submit a valid SELECT statement to `explain_query`; receive
the execution plan representation (steps, estimated rows, index usage) with zero
data rows returned.

**Acceptance Scenarios**:

1. **Given** a valid SELECT against an approved schema, **When** `explain_query`
   is called, **Then** the server returns the query execution plan and no data rows.
2. **Given** a query containing mutation keywords, **When** `explain_query` is
   called, **Then** the server rejects it with the standard forbidden-operation
   message — even though no data execution would occur.
3. **Given** a query targeting an out-of-scope schema, **When** `explain_query`
   is called, **Then** the standard out-of-scope schema error is returned.

---

### Edge Cases

- What happens when a column added to an approved table has a name matching a PII
  keyword but is not actually PII? — Server defaults to masking (safe default per
  constitution §4.3).
- What happens when `search_records` receives an ambiguous intent that could map
  to multiple tables? — Server returns a disambiguation prompt, not a query guess.
- What happens when all concurrent query slots (max 3) are occupied for a session
  when a new call arrives? — New call receives a "server busy" error with guidance
  to retry.
- What happens when `summarize_table` is called on a table with only PII columns?
  — Server returns only a row count; no column-level stats for masked fields.
- What happens if an approved schema is removed from the allowlist while a query
  is in flight? — Query is terminated and the standard out-of-scope schema error
  is returned.

---

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The server MUST expose six MCP tools: `query_data`, `describe_schema`,
  `search_records`, `summarize_table`, `explain_query`, and `list_approved_schemas`.
- **FR-002**: `list_approved_schemas` MUST return only the schemas the caller's
  resolved role is permitted to access; no schema outside the allowlist may be
  disclosed.
- **FR-003**: `describe_schema` MUST accept a schema name and return a structured
  list of table names and column names and data types for that schema; it MUST
  reject any schema outside the approved list.
- **FR-004**: `query_data` MUST accept only parameterized SELECT statements;
  any query containing mutation or DDL keywords MUST be rejected before execution.
- **FR-005**: `query_data` MUST enforce all hard limits: 500-row cap, 30-second
  timeout, 5-join maximum, 3 concurrent queries per session.
- **FR-006**: `search_records` MUST translate a natural-language intent into a
  safe, parameterized SELECT before execution; the derived SQL MUST NOT be
  exposed to the caller.
- **FR-007**: `search_records` MUST apply all the same guardrails as `query_data`
  to the derived query.
- **FR-008**: `summarize_table` MUST return only aggregate statistics (row count,
  column-level min/max/avg/null count); it MUST return zero individual data rows.
- **FR-009**: `summarize_table` MUST suppress or limit statistics for columns
  identified as PII to safe aggregates only (e.g., row count).
- **FR-010**: `explain_query` MUST return the query execution plan and zero data
  rows; it MUST still validate the query for forbidden keywords and schema scope.
- **FR-011**: All six tools MUST apply server-side PII masking middleware to any
  output that includes column values.
- **FR-012**: All six tools MUST emit a structured audit log entry on every
  invocation, including blocked calls, per the Audit & Observability constitution
  principle.
- **FR-013**: All six tools MUST return only sanitized error messages; raw SQL
  errors, table names, column names, and stack traces MUST NOT appear in
  responses.
- **FR-014**: Role MUST be resolved from the caller's authenticated identity token
  on every tool call; role supplied in request parameters MUST be ignored.

### Key Entities

- **MCP Tool**: A named, callable function exposed by the server; has a name,
  input schema, and output schema.
- **Approved Schema**: A database schema name that appears in the server's
  configured allowlist; associated with role-scoped visibility.
- **Query Result**: A bounded set of rows (≤ 500) returned by a tool after PII
  masking is applied.
- **Audit Log Entry**: A structured record of every tool invocation, containing
  the fields defined in the constitution (timestamp, caller identity, tool name,
  query hash, masking metadata, etc.).
- **PII Field Registry**: The server-maintained allowlist of column name patterns
  that trigger masking; unknown column names matching PII keywords default to
  masked.

---

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: All six tools are callable by an authenticated agent and return
  results within 30 seconds for queries meeting complexity limits.
- **SC-002**: 100% of query results containing PII-adjacent columns have masking
  applied before reaching the caller; zero raw PII values appear in any tool
  response.
- **SC-003**: 100% of forbidden-operation attempts (mutation/DDL keywords) are
  rejected before any database execution occurs.
- **SC-004**: Every tool invocation — including blocked and failed calls — produces
  a valid audit log entry with no PII values and no raw query text in the log.
- **SC-005**: `search_records` correctly resolves natural-language intents for
  common filter patterns (equality, range, contains) in under 5 seconds for a
  well-scoped intent.
- **SC-006**: `explain_query` returns an execution plan with zero data rows for
  100% of valid SELECT queries submitted.
- **SC-007**: No error response from any tool contains raw SQL, table names,
  column names, schema names, or stack trace information.
- **SC-008**: `list_approved_schemas` and `describe_schema` return results scoped
  precisely to the caller's resolved role; no out-of-scope schema or table name
  is disclosed.

---

## Assumptions

- The database connection and authentication infrastructure (connection pooling,
  identity token resolution) already exists in the server and will be reused by
  all six tools.
- The approved schema allowlist and PII field name registry are maintained in
  server configuration (not hard-coded) and are loaded at startup.
- `search_records` uses the server's own NL-to-SQL translation layer (not an
  external LLM API call) to avoid sending schema metadata or user intent outside
  the server boundary.
- `explain_query` uses the database engine's native query-plan mechanism
  (e.g., `SET SHOWPLAN_XML ON` / `EXPLAIN`) and does not execute the query.
- The MCP tool framework supports typed input/output schemas per tool, which will
  be used to enforce parameter validation before any server logic runs.
- Role-based access control returns exactly one role per authenticated identity;
  multi-role sessions are out of scope for this feature.
- Mobile and browser-based clients are out of scope; consumers are AI agents and
  developer tooling over the MCP protocol.
