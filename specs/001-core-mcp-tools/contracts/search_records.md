# Tool Contract: `search_records`

**Category**: Data Retrieval  
**Priority**: P3 (User Story 3)  
**Read-only**: ✅ Yes — derives a parameterized SELECT; all `query_data` guardrails apply

---

## Description

Accepts a natural-language description of desired records and translates it into a
safe, parameterized SELECT query, which is then executed under all the same
guardrails as `query_data`. The derived SQL is never exposed to the caller.

---

## Input Schema

```json
{
  "type": "object",
  "properties": {
    "intent": {
      "type": "string",
      "description": "Plain-English description of the records to find. Example: 'find all customers in the retail schema where region is Northeast'."
    },
    "schema_hint": {
      "type": "string",
      "description": "Optional. Preferred schema to search within. Narrows intent resolution."
    }
  },
  "required": ["intent"]
}
```

---

## Output Schema

Same as `query_data` output schema, plus:

```json
{
  "type": "object",
  "properties": {
    "rows":            { "$ref": "#query_data_rows" },
    "row_count":       { "type": "integer" },
    "masking_applied": { "type": "boolean" },
    "masked_fields":   { "type": "array", "items": { "type": "string" } },
    "masking_note":    { "type": "string" },
    "clarification_needed": {
      "type": "string",
      "description": "Present instead of rows when the intent is ambiguous. Ask the caller to clarify."
    }
  }
}
```

When `clarification_needed` is present, `rows` is absent and no query was executed.

---

## Behaviour

1. Resolve `CallerContext`.
2. Pass `intent` + `schema_hint` to `NlToSqlService.Translate()`.
   - Service identifies table name, filter predicates, optional ORDER BY using
     pattern matching against the schema's known tables (from `describe_schema`
     metadata).
   - If ambiguous → return `AmbiguousIntentResult` with disambiguation message.
   - If intent implies mutation → immediately reject (forbidden operation).
3. If unambiguous: construct `QueryRequest` from translated SQL + parameters.
4. Execute the full `query_data` validation + execution pipeline.
5. Return `QueryResult` (same shape as `query_data`, derived SQL not included).

---

## Error Responses

| Condition | Response |
|---|---|
| Ambiguous intent | `clarification_needed` field with disambiguation prompt; no query executed |
| Intent implies mutation | `"This operation is not permitted on this server."` |
| All `query_data` limit/scope errors | Same as `query_data` |

---

## Examples

**Unambiguous request**:
```json
{ "intent": "find all customers in the retail schema where region is Northeast" }
```
→ Returns same response shape as `query_data` with masked rows.

**Ambiguous request**:
```json
{ "intent": "find records for user 42" }
```
→ Response:
```json
{
  "clarification_needed": "Multiple tables match 'user'. Please specify the schema and table, e.g. 'find records in retail.Customers where CustomerID is 42'."
}
```

**Mutation attempt**:
```json
{ "intent": "delete all customers where region is Northeast" }
```
→ Response: `"This operation is not permitted on this server."`
