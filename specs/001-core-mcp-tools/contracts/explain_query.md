# Tool Contract: `explain_query`

**Category**: Developer Tooling  
**Priority**: P5 (User Story 5)  
**Read-only**: ✅ Yes — uses `SET SHOWPLAN_XML ON`; query is never executed; zero data rows returned

---

## Description

Returns the SQL Server estimated execution plan for a SELECT query without
executing it. The plan is summarized as structured steps (operator, estimated rows,
index used) — the raw XML plan is not returned. All query validation rules
(keyword block, schema scope) apply even though no data is returned.

---

## Input Schema

```json
{
  "type": "object",
  "properties": {
    "sql": {
      "type": "string",
      "description": "Parameterized SELECT statement to explain. Must pass all query_data validation rules."
    },
    "parameters": {
      "type": "object",
      "additionalProperties": true,
      "description": "Named parameter values. Used for plan generation (SQL Server uses them for cardinality estimates)."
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
    "estimated_total_cost": { "type": "number", "description": "SQL Server estimated cost units." },
    "steps": {
      "type": "array",
      "items": {
        "type": "object",
        "properties": {
          "operator":       { "type": "string" },
          "estimated_rows": { "type": "number" },
          "index_used":     { "type": "string", "nullable": true },
          "warning":        { "type": "string", "nullable": true }
        },
        "required": ["operator", "estimated_rows"]
      }
    }
  },
  "required": ["estimated_total_cost", "steps"]
}
```

---

## Behaviour

1. Resolve `CallerContext`.
2. Validate `schema_name` via `SchemaValidationService`.
3. Validate `sql` via `QueryValidationService` (same rules as `query_data`).
4. Open a separate DB connection; execute:
   ```sql
   SET SHOWPLAN_XML ON;
   -- [parameterized query here]
   SET SHOWPLAN_XML OFF;
   ```
   The query is **not** executed; SQL Server returns only the plan XML.
5. Parse plan XML — extract `PhysicalOp`, `EstimateRows`, `IndexName`, `Warnings`
   from `<RelOp>` elements.
6. Summarize into `QueryPlanStep` list; compute `EstimatedTotalCost` from root
   `<StmtSimple CachedPlanSize ...>`.
7. Raw XML is discarded — never returned to caller.
8. Emit audit log (QueryHash of the `sql`, `RowCountReturned = 0`).
9. Return `QueryPlan`.

---

## Error Responses

| Condition | Response |
|---|---|
| Mutation/DDL keyword detected | `"This operation is not permitted on this server."` |
| Schema out of scope | `"Query could not be completed. Contact your administrator."` |
| `SHOWPLAN` permission denied | `"Query could not be completed. Contact your administrator."` |
| Unauthenticated | `"Access denied. Please verify your credentials."` |
| Any unexpected error | `"Query could not be completed. Contact your administrator."` |

---

## Example

**Request**:
```json
{
  "schema_name": "retail",
  "sql": "SELECT CustomerID, Region FROM retail.Customers WHERE Region = @region",
  "parameters": { "region": "Northeast" }
}
```

**Response**:
```json
{
  "estimated_total_cost": 0.0032,
  "steps": [
    { "operator": "Index Seek",  "estimated_rows": 42, "index_used": "IX_Customers_Region", "warning": null },
    { "operator": "Select",      "estimated_rows": 42, "index_used": null, "warning": null }
  ]
}
```
