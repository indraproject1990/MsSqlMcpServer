# Tool Contract: `describe_schema`

**Category**: Discovery  
**Priority**: P1 (User Story 1)  
**Read-only**: ✅ Yes — queries `INFORMATION_SCHEMA.COLUMNS` on approved schema only

---

## Description

Returns the tables and columns of a specified approved schema. Includes column
names, data types, and nullability. PII column names are returned with a `[PII]`
marker; their data type is suppressed.

---

## Input Schema

```json
{
  "type": "object",
  "properties": {
    "schema_name": {
      "type": "string",
      "description": "The name of the schema to describe. Must be in the caller's approved schema list."
    }
  },
  "required": ["schema_name"]
}
```

---

## Output Schema

```json
{
  "type": "object",
  "properties": {
    "schema_name": { "type": "string" },
    "tables": {
      "type": "array",
      "items": {
        "type": "object",
        "properties": {
          "table_name": { "type": "string" },
          "columns": {
            "type": "array",
            "items": {
              "type": "object",
              "properties": {
                "column_name":      { "type": "string" },
                "data_type":        { "type": "string", "description": "Suppressed ([PII]) for PII columns." },
                "is_nullable":      { "type": "boolean" },
                "is_pii":           { "type": "boolean" }
              },
              "required": ["column_name", "data_type", "is_nullable", "is_pii"]
            }
          }
        },
        "required": ["table_name", "columns"]
      }
    }
  },
  "required": ["schema_name", "tables"]
}
```

---

## Behaviour

1. Resolve `CallerContext`.
2. Validate `schema_name` against `SchemaValidationService` (approved list for caller's role).
3. Execute parameterized query against `INFORMATION_SCHEMA.COLUMNS` filtered by
   `TABLE_SCHEMA = @schemaName`.
4. For each column, check `PiiMaskingService.IsPiiField(columnName)`:
   - If PII → set `is_pii = true`, set `data_type = "[PII]"`.
5. Emit audit log entry.
6. Return structured table/column list.

---

## SQL Executed (server-internal, not exposed to caller)

```sql
SELECT TABLE_NAME, COLUMN_NAME, DATA_TYPE, IS_NULLABLE
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = @schemaName
ORDER BY TABLE_NAME, ORDINAL_POSITION;
```

---

## Error Responses

| Condition | Response |
|---|---|
| `schema_name` not in approved list | `"Query could not be completed. Contact your administrator."` |
| Unauthenticated | `"Access denied. Please verify your credentials."` |
| Any unexpected error | `"Query could not be completed. Contact your administrator."` |

---

## Example

**Request**: `describe_schema` `{ "schema_name": "retail" }`

**Response** (abbreviated):
```json
{
  "schema_name": "retail",
  "tables": [
    {
      "table_name": "Customers",
      "columns": [
        { "column_name": "CustomerID",  "data_type": "int",      "is_nullable": false, "is_pii": false },
        { "column_name": "FirstName",   "data_type": "[PII]",    "is_nullable": false, "is_pii": true  },
        { "column_name": "Email",       "data_type": "[PII]",    "is_nullable": true,  "is_pii": true  },
        { "column_name": "Region",      "data_type": "nvarchar", "is_nullable": true,  "is_pii": false }
      ]
    }
  ]
}
```
