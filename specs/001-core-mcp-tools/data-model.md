# Data Model: Core MCP Tool Suite

**Feature**: `001-core-mcp-tools`  
**Date**: 2026-04-26

---

## Entities

### CallerContext

Resolved from the MCP request on every tool invocation. Never accepted from
request parameters.

| Field | Type | Description |
|---|---|---|
| `Identity` | `string` | Caller identity string from MCP request context |
| `Role` | `CallerRole` | Resolved role enum; AI Agent by default if ambiguous |
| `SessionId` | `string` | MCP session identifier for concurrency tracking |

**CallerRole enum**: `AIAgent` (lowest privilege), `Developer`, `QAAnalyst`, `DBAAdmin`

**Validation rules**:
- If `Identity` cannot be resolved → deny with authentication failure response.
- Role always resolves to `AIAgent` if the identity maps to no configured role.

---

### QueryRequest

Input to `query_data` and `explain_query`.

| Field | Type | Description |
|---|---|---|
| `Sql` | `string` | Parameterized SELECT statement supplied by caller |
| `Parameters` | `Dictionary<string, object?>` | Named parameter values |
| `SchemaName` | `string` | Target schema (validated against approved list) |

**Validation rules**:
- `Sql` must not be null or empty.
- `Sql` must pass `QueryValidationService.Validate()` — keyword block, join count
  check, and `SELECT *` on PII tables check — before any DB call.
- `SchemaName` must pass `SchemaValidationService.IsApproved()`.
- Parameters are bound via Dapper `DynamicParameters` — no string concatenation.

---

### SearchIntent

Input to `search_records` before NL-to-SQL translation.

| Field | Type | Description |
|---|---|---|
| `IntentText` | `string` | Natural-language description of the desired records |
| `SchemaHint` | `string?` | Optional schema name to narrow resolution |

**Validation rules**:
- `IntentText` must not be null or empty.
- After translation, the derived `QueryRequest` is subject to all standard
  query validation rules.
- If intent is ambiguous, `NlToSqlService` returns an `AmbiguousIntentResult`
  and no query is executed.

---

### QueryResult

Output of `query_data`, `search_records`, and `summarize_table`.

| Field | Type | Description |
|---|---|---|
| `Rows` | `IReadOnlyList<IReadOnlyDictionary<string, object?>>` | Masked result rows |
| `RowCount` | `int` | Number of rows returned (≤ 500) |
| `MaskingApplied` | `bool` | True if any PII field was masked |
| `MaskedFields` | `IReadOnlyList<string>` | Names of fields that were masked |
| `MaskingNote` | `string?` | Standard declaration if masking was applied |

**Masking note value** (when `MaskingApplied = true`):
> "Note: Sensitive fields in this result have been masked per data protection policy."

---

### SchemaInfo

Output of `list_approved_schemas`.

| Field | Type | Description |
|---|---|---|
| `Schemas` | `IReadOnlyList<string>` | Schema names visible to the caller's role |

---

### TableInfo

Output of `describe_schema`.

| Field | Type | Description |
|---|---|---|
| `SchemaName` | `string` | Schema name |
| `Tables` | `IReadOnlyList<ColumnInfo>` | All columns across all tables in the schema |

---

### ColumnInfo

| Field | Type | Description |
|---|---|---|
| `TableName` | `string` | Table name |
| `ColumnName` | `string` | Column name |
| `DataType` | `string` | SQL data type (e.g., `nvarchar`, `int`, `datetime2`) |
| `IsNullable` | `bool` | Whether the column accepts NULL |
| `IsPiiSuppressed` | `bool` | True if column is in the PII registry (name only shown, type hidden) |

**Note**: `ColumnInfo` never exposes the PII field's actual data type when
`IsPiiSuppressed = true` — only the column name and a `[PII]` marker are returned.

---

### SummaryResult

Output of `summarize_table`.

| Field | Type | Description |
|---|---|---|
| `SchemaName` | `string` | Target schema |
| `TableName` | `string` | Target table |
| `TotalRowCount` | `long` | Total rows in table |
| `ColumnStats` | `IReadOnlyList<ColumnStat>` | Per-column statistics |

### ColumnStat

| Field | Type | Description |
|---|---|---|
| `ColumnName` | `string` | Column name |
| `IsPiiSuppressed` | `bool` | True if column is PII — only row count returned |
| `NullCount` | `long?` | Null if `IsPiiSuppressed` |
| `DistinctCount` | `long?` | Null if `IsPiiSuppressed` |
| `MinValue` | `string?` | Null if `IsPiiSuppressed` or non-comparable type |
| `MaxValue` | `string?` | Null if `IsPiiSuppressed` or non-comparable type |

---

### QueryPlan

Output of `explain_query`.

| Field | Type | Description |
|---|---|---|
| `Steps` | `IReadOnlyList<QueryPlanStep>` | Ordered list of execution steps |
| `EstimatedTotalCost` | `double` | Estimated total cost from SQL Server plan |

### QueryPlanStep

| Field | Type | Description |
|---|---|---|
| `Operator` | `string` | Operator name (e.g., `Index Seek`, `Hash Join`) |
| `EstimatedRows` | `double` | SQL Server's estimated row count for this step |
| `IndexUsed` | `string?` | Index name if an index seek/scan was used |
| `Warning` | `string?` | Any SQL Server plan warning (e.g., missing index hint) |

---

### AuditLogEntry

Emitted on every tool invocation. Never contains raw query text or PII values.

| Field | Type | Description |
|---|---|---|
| `TimestampUtc` | `DateTimeOffset` | UTC timestamp of invocation |
| `CallerIdentity` | `string` | Resolved caller identity (from `CallerContext`) |
| `CallerRole` | `string` | Resolved role string |
| `ToolName` | `string` | MCP tool name (e.g., `query_data`) |
| `QueryHash` | `string?` | SHA-256 of normalized query; null for non-query tools |
| `SchemaTargeted` | `string?` | Approved schema name; null if no schema targeted |
| `RowCountReturned` | `int` | Number of rows returned (0 for blocked calls) |
| `MaskingApplied` | `bool` | Whether PII masking was applied |
| `PiiFieldsMasked` | `IReadOnlyList<string>` | Field names that were masked |
| `DurationMs` | `long` | Wall-clock duration in milliseconds |
| `QueryBlocked` | `bool` | True if the request was blocked before execution |
| `BlockReason` | `string?` | Human-readable block reason (no schema/SQL details) |

---

### PiiMaskingOptions (configuration POCO)

Loaded from `appsettings.json` → `PiiFieldRegistry` section.

| Field | Type | Description |
|---|---|---|
| `Redact` | `string[]` | Column names → return `[REDACTED]` |
| `MaskName` | `string[]` | Column names → return initials (`J. D.`) |
| `MaskEmail` | `string[]` | Column names → return `j***@***.com` |
| `MaskPhone` | `string[]` | Column names → return `***-***-NNNN` |
| `MaskAccount` | `string[]` | Column names → return `****NNNN` |
| `MaskDob` | `string[]` | Column names → return year only (`19**`) |
| `RoleGated` | `string[]` | Column names → apply role-based visibility check |
| `KeywordFallbackPatterns` | `string[]` | Substring patterns; unknown columns matching → default masked |

---

## State Transitions

### Query Execution Lifecycle

```
Request received
      │
      ▼
CallerContextService.Resolve()
      │ ── fail ──▶ AuditLog(blocked) → AuthenticationFailureResponse
      ▼
ConcurrencyGuard.Acquire(sessionId)
      │ ── at limit ──▶ AuditLog(blocked) → ServerBusyResponse
      ▼
SchemaValidationService.IsApproved(schemaName)
      │ ── rejected ──▶ AuditLog(blocked) → OutOfScopeSchemaResponse
      ▼
QueryValidationService.Validate(sql)
      │ ── rejected ──▶ AuditLog(blocked) → ForbiddenOperationResponse
      ▼
MsSqlService.ExecuteAsync(request, timeout=30s)
      │ ── timeout ──▶ AuditLog(blocked) → TimeoutResponse
      │ ── >500 rows ──▶ AuditLog(blocked) → RowLimitResponse
      ▼
PiiMaskingService.Mask(rows)
      ▼
AuditLog(success)
      ▼
QueryResult returned to caller
```

---

## Configuration Schema (`appsettings.json` additions)

```json
{
  "AllowedSchemas": {
    "AIAgent":    ["schema_a", "schema_b"],
    "Developer":  ["schema_a", "schema_b", "schema_staging"],
    "QAAnalyst":  ["schema_a", "schema_b"],
    "DBAAdmin":   ["*"]
  },
  "QueryLimits": {
    "MaxRows": 500,
    "TimeoutSeconds": 30,
    "MaxJoins": 5,
    "MaxConcurrentQueriesPerSession": 3
  },
  "PiiFieldRegistry": {
    "Redact": ["SSN","TaxID","NationalID","Diagnosis","Condition","MedicalRecord",
               "Prescription","LabResult","TreatmentPlan","Salary","Compensation","Bonus"],
    "MaskName": ["FirstName","LastName","FullName"],
    "MaskEmail": ["Email","ContactEmail","WorkEmail"],
    "MaskPhone": ["PhoneNumber","Mobile","Fax"],
    "MaskAccount": ["AccountNo","BankAccount","CardNumber"],
    "MaskDob": ["DateOfBirth","DOB","BirthDate"],
    "RoleGated": ["EmployeeID","Department","ManagerID"],
    "KeywordFallbackPatterns": ["name","email","phone","ssn","dob","account","health","medical"]
  },
  "RoleMap": {
    "ai-agent":  "AIAgent",
    "developer": "Developer",
    "qa":        "QAAnalyst",
    "dba":       "DBAAdmin"
  }
}
```
