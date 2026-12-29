# Tool Contract: `query_data`

**Category**: Data Retrieval  
**Priority**: P2 (User Story 2)  
**Read-only**: ✅ Yes — SELECT only; mutation/DDL keywords are rejected pre-execution

---

## Description

Executes a caller-supplied parameterized SELECT query against an approved schema
and returns the result set with PII masking applied. All hard limits (row count,
timeout, join count, concurrency) are enforced server-side.

---

## Input Schema

```json
{
  "type": "object",
  "properties": {
    "sql": {
      "type": "string",
      "description": "Parameterized SELECT statement. Use @paramName placeholders for all variable values."
    },
    "parameters": {
      "type": "object",
      "additionalProperties": true,
      "description": "Key-value map of named parameter values (matched to @paramName in sql)."
    },
    "schema_name": {
      "type": "string",
      "description": "The schema the query targets. Must be in the caller's approved schema list."
    }
  },
  "required": ["sql", "schema_name"]
}
```

---

## Output Schema

```json
{
  "type": "object",
  "properties": {
    "rows": {
      "type": "array",
      "items": { "type": "object", "additionalProperties": true },
      "description": "Result rows with PII fields masked. Max 500 rows."
    },
    "row_count": { "type": "integer" },
    "masking_applied": { "type": "boolean" },
    "masked_fields": {
      "type": "array",
      "items": { "type": "string" }
    },
    "masking_note": {
      "type": "string",
      "description": "Present when masking_applied is true."
    }
  },
  "required": ["rows", "row_count", "masking_applied", "masked_fields"]
}
```

---

## Behaviour

1. Resolve `CallerContext`.
2. Validate `schema_name` via `SchemaValidationService`.
3. Validate `sql` via `QueryValidationService`:
   - Blocked keywords: `INSERT`, `UPDATE`, `DELETE`, `MERGE`, `DROP`, `ALTER`,
     `CREATE`, `TRUNCATE`, `GRANT`, `REVOKE`, `EXEC`, `xp_`, `sp_`,
     and any non-SELECT DML/DDL patterns.
   - Join count: count `JOIN` tokens; reject if > 5.
   - `SELECT *` on known PII table: reject.
4. Acquire concurrency slot (max 3 per session); reject if at limit.
5. Execute via `MsSqlService` with `CommandTimeout = 30`.
6. Enforce 500-row cap via `OFFSET 0 FETCH NEXT 501` wrapper — if 501 rows
   returned, discard all and return row-limit error.
7. Apply `PiiMaskingService.Mask(rows)`.
8. Emit audit log.
9. Return `QueryResult`.

---

## Hard Limits

| Limit | Value | Error response |
|---|---|---|
| Max rows | 500 | `"Result set too large. Please add filters to narrow your query."` |
| Query timeout | 30 s | `"The request took too long. Please refine your query."` |
| Max joins | 5 | `"This operation is not permitted on this server."` |
| Concurrent queries/session | 3 | `"Query could not be completed. Contact your administrator."` |

---

## Error Responses

| Condition | Response |
|---|---|
| Mutation/DDL keyword detected | `"This operation is not permitted on this server."` |
| Schema out of scope | `"Query could not be completed. Contact your administrator."` |
| Row limit exceeded | `"Result set too large. Please add filters to narrow your query."` |
| Timeout | `"The request took too long. Please refine your query."` |
| Unauthenticated | `"Access denied. Please verify your credentials."` |
| Any unexpected error | `"Query could not be completed. Contact your administrator."` |

---

## Example

**Request**:
```json
{
  "schema_name": "retail",
  "sql": "SELECT CustomerID, FirstName, Email, Region FROM retail.Customers WHERE Region = @region ORDER BY CustomerID OFFSET 0 FETCH NEXT 20 ROWS ONLY",
  "parameters": { "region": "Northeast" }
}
```

**Response**:
```json
{
  "row_count": 2,
  "masking_applied": true,
  "masked_fields": ["FirstName", "Email"],
  "masking_note": "Note: Sensitive fields in this result have been masked per data protection policy.",
  "rows": [
    { "CustomerID": 101, "FirstName": "J. D.", "Email": "j***@***.com", "Region": "Northeast" },
    { "CustomerID": 102, "FirstName": "S. M.", "Email": "s***@***.com", "Region": "Northeast" }
  ]
}
```
