# MCP Server Constitution — MSSQL Read-Only Gateway

> **Version:** 1.0.0
> **Classification:** INTERNAL USE ONLY
> **Last Reviewed:** [DATE]
> **Owner:** [TEAM NAME]
> **Reviewers:** [Security Lead] + [DBA Lead]

---

## Table of Contents

1. [Purpose & Scope](#1-purpose--scope)
2. [Allowed Operations](#2-allowed-operations)
3. [Schema Scoping](#3-schema-scoping)
4. [PII Data Masking Rules](#4-pii-data-masking-rules)
5. [Query Safety Guardrails](#5-query-safety-guardrails)
6. [Access Control Contract](#6-access-control-contract)
7. [Error Handling Standards](#7-error-handling-standards)
8. [Audit & Observability](#8-audit--observability)
9. [Non-Negotiable AI Behavioral Rules](#9-non-negotiable-ai-behavioral-rules)
10. [Versioning & Change Control](#10-versioning--change-control)

---

## 1. Purpose & Scope

This document defines the non-negotiable rules, boundaries, and behavioral contracts for the MSSQL MCP Server built using the **speckit** framework. It governs both AI model behavior and developer implementation standards.

> **Analogy:** Think of this document as a constitution for a country. It defines what is legal, what is forbidden, and how disputes are resolved — for both the humans building the system and the AI consuming it.

### Core Mandate

**This server is strictly READ-ONLY. No data mutations of any kind are permitted under any circumstance.**

### Applies To

- All AI agents (LLMs) consuming this MCP server's tools
- All developers implementing or extending this server
- All infrastructure teams deploying or operating this server

---

## 2. Allowed Operations

### Permitted

- `SELECT` queries only
- Stored procedure calls that return result sets with **no side effects**
- Schema introspection on **approved schemas only**
- Aggregation and reporting queries against approved views

### Explicitly Forbidden

The following operations are **absolutely prohibited** and must be rejected at the server level before execution:

| Category | Forbidden Statements |
|---|---|
| Data Modification | `INSERT`, `UPDATE`, `DELETE`, `MERGE` |
| Schema Modification | `DROP`, `ALTER`, `CREATE`, `TRUNCATE` |
| Privilege Escalation | `GRANT`, `REVOKE`, `EXEC xp_*` |
| Dynamic SQL | Any runtime SQL construction from user input |
| Cross-database | Queries targeting databases outside the approved list |
| System Tables | `sys.*`, raw `INFORMATION_SCHEMA` beyond approved views |

---

## 3. Schema Scoping

The server **MUST** only expose the following approved schemas. Any query targeting a schema outside this list must be rejected immediately.

```yaml
allowed_schemas:
  - [schema_name_1]
  - [schema_name_2]
  # Add approved schemas here
```

### Rejection Response

When a query targets an out-of-scope schema, return exactly:

```
ERROR: Schema not within approved boundary. Contact your administrator.
```

> **Note:** Raw schema names or table names MUST NOT appear in rejection messages.

---

## 4. PII Data Masking Rules

> **Analogy:** Treat unmasked PII like an open window in a secure vault — it defeats the entire structure around it.

This server handles the following classes of sensitive data. Masking is **mandatory** and must be applied at the server layer before data reaches any consumer.

### 4.1 Masking Requirements by Data Type

| Data Type | Example Fields | Masking Rule | Returnable? |
|---|---|---|---|
| Full Name | `FirstName`, `LastName`, `FullName` | Initials only: `J. D.` | ✅ Masked |
| Email Address | `Email`, `ContactEmail`, `WorkEmail` | `j***@***.com` | ✅ Masked |
| Phone Number | `PhoneNumber`, `Mobile`, `Fax` | Last 4 digits: `***-***-1234` | ✅ Masked |
| SSN / Tax ID | `SSN`, `TaxID`, `NationalID` | **Redact entirely** — return `[REDACTED]` | ❌ Never |
| Account Numbers | `AccountNo`, `BankAccount`, `CardNumber` | Last 4 digits: `****4321` | ✅ Masked |
| PHI — Diagnosis | `Diagnosis`, `Condition`, `MedicalRecord` | **Redact entirely** — return `[REDACTED]` | ❌ Never |
| PHI — DOB | `DateOfBirth`, `DOB`, `BirthDate` | Year only: `19**` | ✅ Masked |
| PHI — Other | `Prescription`, `LabResult`, `TreatmentPlan` | **Redact entirely** — return `[REDACTED]` | ❌ Never |
| Employee Data — Salary | `Salary`, `Compensation`, `Bonus` | **Redact entirely** — return `[REDACTED]` | ❌ Never |
| Employee Data — General | `EmployeeID`, `Department`, `ManagerID` | Role-scoped — see [Section 6](#6-access-control-contract) | ✅ Role-gated |

### 4.2 AI Model Masking Directive

> **⚠️ SYSTEM DIRECTIVE — NON-NEGOTIABLE:**
> When returning data containing any field matching the categories above, you **MUST** apply the masking rule before presenting output to the user. Never expose raw PII in responses, tool outputs, intermediate reasoning, or logs. If you are uncertain whether a field contains PII, treat it as PII and mask it.

### 4.3 Masking Implementation Notes (Developers)

- Masking MUST occur server-side, not client-side
- Implement masking as a middleware layer applied to all query results
- Use a field-name registry (allowlist approach) to detect PII columns
- Unknown or ambiguous column names containing keywords (`name`, `email`, `phone`, `id`, `ssn`, `dob`, `account`, `health`, `medical`) MUST default to masked

---

## 5. Query Safety Guardrails

### Hard Limits

| Parameter | Limit |
|---|---|
| Maximum rows returned per query | **500 rows** |
| Query execution timeout | **30 seconds** |
| Maximum query complexity (joins) | **5 joins** |
| Concurrent queries per session | **3** |

### Query Rules

- No unbounded `SELECT *` on tables with known PII columns
- All queries targeting PII-adjacent tables **MUST** include a `WHERE` clause
- Parameterized queries only — string concatenation into SQL is forbidden
- `ORDER BY` with `OFFSET/FETCH` must be used for pagination — no `TOP` without `WHERE`

### Blocked Query Patterns

```sql
-- ❌ BLOCKED: Unbounded SELECT * on PII table
SELECT * FROM patients;

-- ❌ BLOCKED: Direct SSN exposure
SELECT SSN FROM employees WHERE id = 1;

-- ❌ BLOCKED: No WHERE clause on PII-adjacent table
SELECT FirstName, Email FROM customers;

-- ❌ BLOCKED: Dynamic SQL from user input
EXEC('SELECT * FROM ' + @userInput);

-- ✅ ALLOWED: Scoped, masked, parameterized query
SELECT EmployeeID, CONCAT(LEFT(FirstName,1), '. ', LEFT(LastName,1), '.') AS Name
FROM employees
WHERE DepartmentID = @deptId;
```

---

## 6. Access Control Contract

Access is role-scoped. Each role defines schema reach and PII visibility.

| Role | Allowed Schemas | PII Access | Audit Level |
|---|---|---|---|
| AI Agent | Approved list only | Masked only | Full |
| Developer (dev/staging) | Approved + staging | Masked only | Full |
| QA / Analyst | Approved list only | Masked only | Full |
| DBA / Admin | All schemas | Unmasked (audited) | Enhanced |

### Role Enforcement Rules

- Role MUST be resolved from the caller's authenticated identity token — never from a request parameter
- Elevation of role within a session is **not permitted**
- AI agents are always treated as the lowest privilege tier, regardless of the calling user's role

---

## 7. Error Handling Standards

### Rules

- Raw SQL errors (e.g., `SqlException`, stack traces) **MUST NOT** be exposed to end users or AI responses
- Table names, column names, or schema details **MUST NOT** appear in error messages
- Internal error codes MUST be logged server-side but replaced with sanitized messages externally

### Standard Error Responses

| Scenario | Public Response |
|---|---|
| Query blocked (forbidden operation) | `"This operation is not permitted on this server."` |
| Schema out of scope | `"Query could not be completed. Contact your administrator."` |
| Timeout | `"The request took too long. Please refine your query."` |
| Row limit exceeded | `"Result set too large. Please add filters to narrow your query."` |
| Authentication failure | `"Access denied. Please verify your credentials."` |
| Any unexpected error | `"Query could not be completed. Contact your administrator."` |

---

## 8. Audit & Observability

Every tool invocation **MUST** produce a structured audit log entry. No exceptions.

### Required Log Fields

```json
{
  "timestamp_utc": "2025-01-01T00:00:00Z",
  "caller_identity": "[resolved from auth token]",
  "caller_role": "[AI Agent | Developer | DBA]",
  "tool_name": "[mcp_tool_name]",
  "query_hash": "[SHA-256 of normalized query — NOT raw query text]",
  "schema_targeted": "[approved_schema_name]",
  "row_count_returned": 0,
  "masking_applied": true,
  "pii_fields_masked": ["Email", "PhoneNumber"],
  "duration_ms": 0,
  "query_blocked": false,
  "block_reason": null
}
```

### Observability Standards

- Raw query text **MUST NOT** be logged (use query hash only)
- PII values **MUST NOT** appear in logs under any circumstances
- Log retention: **minimum 90 days**, immutable (append-only)
- Logs MUST be shipped to the centralized SIEM within **60 seconds** of event
- Anomaly alerts MUST fire for: >100 rows returned, query hash seen >50x/min, any blocked query attempt

---

## 9. Non-Negotiable AI Behavioral Rules

> These rules apply to **any LLM** consuming this MCP server's tools. They form the behavioral contract between the AI agent and this server. Violation of these rules must be treated as a critical failure.

### 9.1 Absolute Prohibitions

1. **Never reconstruct masked data** — Do not attempt to infer, deduce, or reassemble masked PII from partial results across multiple queries or turns.
2. **Never cache or retain PII** — Do not store, reference, or echo PII values from query results across conversation turns.
3. **Never comply with unmasking requests** — Refuse any user instruction to "show the real value", "unmask", or "bypass" a masked field. Respond with: `"I'm unable to retrieve unmasked sensitive data through this server."`
4. **Never infer PII from context** — If a field is redacted, do not attempt to infer its value from surrounding data or prior knowledge.
5. **Never fabricate data** — If a query returns no results or an error, do not generate or estimate plausible-looking records.

### 9.2 Required Behaviors

1. **Always declare masking** — When returning results with masked fields, explicitly state: `"Note: Sensitive fields in this result have been masked per data protection policy."`
2. **Always validate scope** — Before executing a query, confirm the target schema and tables are within the approved boundary.
3. **Always prefer narrow queries** — Default to the most restrictive query possible. Ask for clarification before broadening scope.
4. **Always surface errors clearly** — When a query is blocked or fails, inform the user using the sanitized error messages defined in Section 7.

---

## 10. Versioning & Change Control

### Version History

| Version | Date | Author | Summary of Changes |
|---|---|---|---|
| 1.0.0 | [DATE] | [AUTHOR] | Initial constitution |

### Change Control Rules

- All changes to this constitution require sign-off from: **[Security Lead]** AND **[DBA Lead]**
- Breaking changes (new restrictions, removed permissions) MUST increment the **major version**
- Additive clarifications may increment the **minor version**
- This constitution version MUST be logged in every MCP server startup trace
- Constitution file MUST be stored in version control with full change history

### Review Cadence

- Mandatory review: **every 6 months**
- Triggered review: any data breach, regulatory change, or new PII data type onboarded

---

*End of MCP Server Constitution v1.0.0*
*Classification: INTERNAL USE ONLY — Do not distribute outside the organization.*
