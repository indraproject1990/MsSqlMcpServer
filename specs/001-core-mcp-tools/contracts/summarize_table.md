# Tool Contract: `summarize_table`

**Category**: Aggregation  
**Priority**: P4 (User Story 4)  
**Read-only**: ✅ Yes — executes aggregate-only queries; zero row-level data returned

---

## Description

Returns column-level aggregate statistics (row count, distinct values, null count,
min/max for safe columns) for a specified table. No individual rows are returned.
PII columns return only a suppressed marker — no statistical values.

---

## Input Schema

```json
{
  "type": "object",
  "properties": {
    "schema_name": {
      "type": "string",
      "description": "The schema containing the target table."
    },
    "table_name": {
      "type": "string",
      "description": "The table to summarize."
    }
  },
  "required": ["schema_name", "table_name"]
}
```

---

## Output Schema

```json
{
  "type": "object",
  "properties": {
    "schema_name":     { "type": "string" },
    "table_name":      { "type": "string" },
    "total_row_count": { "type": "integer" },
    "column_stats": {
      "type": "array",
      "items": {
        "type": "object",
        "properties": {
          "column_name":     { "type": "string" },
          "is_pii":          { "type": "boolean" },
          "null_count":      { "type": "integer", "description": "Null when is_pii is true." },
          "distinct_count":  { "type": "integer", "description": "Null when is_pii is true." },
          "min_value":       { "type": "string",  "description": "Null when is_pii is true or type is non-comparable." },
          "max_value":       { "type": "string",  "description": "Null when is_pii is true or type is non-comparable." }
        },
        "required": ["column_name", "is_pii"]
      }
    }
  },
  "required": ["schema_name", "table_name", "total_row_count", "column_stats"]
}
```

---

## Behaviour

1. Resolve `CallerContext`.
2. Validate `schema_name` via `SchemaValidationService`.
3. Validate `table_name` is in the approved schema's table list (via
   `INFORMATION_SCHEMA.TABLES` check).
4. Retrieve column list for the table; classify each column via `PiiMaskingService`.
5. Build aggregate SQL: for each non-PII column, generate `COUNT(*)`,
   `COUNT(DISTINCT col)`, `COUNT(*) - COUNT(col)` (null count), and for numeric/
   date columns `MIN(col)`, `MAX(col)`. PII columns are excluded from all
   aggregates except total row count.
6. Execute single aggregate query (parameterized `@schemaName`, `@tableName`).
7. Emit audit log.
8. Return `SummaryResult` — no row-level data.

---

## Error Responses

| Condition | Response |
|---|---|
| Schema out of scope | `"Query could not be completed. Contact your administrator."` |
| Table not found in approved schema | `"Query could not be completed. Contact your administrator."` |
| Timeout | `"The request took too long. Please refine your query."` |
| Unauthenticated | `"Access denied. Please verify your credentials."` |
| Any unexpected error | `"Query could not be completed. Contact your administrator."` |

---

## Example

**Request**:
```json
{ "schema_name": "retail", "table_name": "Customers" }
```

**Response**:
```json
{
  "schema_name": "retail",
  "table_name": "Customers",
  "total_row_count": 15420,
  "column_stats": [
    { "column_name": "CustomerID", "is_pii": false, "null_count": 0, "distinct_count": 15420, "min_value": "1",    "max_value": "15420" },
    { "column_name": "FirstName",  "is_pii": true  },
    { "column_name": "Email",      "is_pii": true  },
    { "column_name": "Region",     "is_pii": false, "null_count": 42, "distinct_count": 8, "min_value": "East", "max_value": "West" }
  ]
}
```
