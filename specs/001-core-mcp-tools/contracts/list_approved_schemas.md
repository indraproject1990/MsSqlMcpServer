# Tool Contract: `list_approved_schemas`

**Category**: Discovery  
**Priority**: P1 (User Story 1)  
**Read-only**: ✅ Yes — no SQL executed; reads from server configuration only

---

## Description

Returns the list of database schema names that the authenticated caller is
permitted to query, based on their resolved role. No SQL is executed; the result
is derived from the `AllowedSchemas` server configuration.

---

## Input Schema

```json
{
  "type": "object",
  "properties": {},
  "required": []
}
```

No parameters. Role is resolved from the MCP request context; no caller-supplied
schema filter is accepted.

---

## Output Schema

```json
{
  "type": "object",
  "properties": {
    "schemas": {
      "type": "array",
      "items": { "type": "string" },
      "description": "Schema names the caller may access."
    }
  },
  "required": ["schemas"]
}
```

---

## Behaviour

1. Resolve `CallerContext` (identity + role) from MCP request context.
2. Look up `AllowedSchemas[role]` from server configuration.
3. Emit audit log entry (tool_name = `list_approved_schemas`, no query hash).
4. Return `schemas` array.

If role cannot be resolved → return authentication failure message; emit blocked
audit log.

---

## Error Responses

| Condition | Response |
|---|---|
| Unauthenticated / role unresolvable | `"Access denied. Please verify your credentials."` |
| Any unexpected error | `"Query could not be completed. Contact your administrator."` |

---

## Example

**Request**: `list_approved_schemas` (no args)

**Response**:
```json
{
  "schemas": ["retail", "finance"]
}
```
