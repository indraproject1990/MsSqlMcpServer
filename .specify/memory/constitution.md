<!--
SYNC IMPACT REPORT
==================
Version change: (template) → 1.0.0
Added sections: All (initial population from mcp-server-constitution.md)
Removed sections: None
Templates requiring updates:
  - .specify/templates/plan-template.md ✅ no structural changes required; Constitution Check gate added
  - .specify/templates/spec-template.md ✅ no structural changes required
  - .specify/templates/tasks-template.md ✅ no structural changes required
Deferred items: None — all placeholders resolved.
-->

# MSSQL MCP Server Constitution

> **Classification:** INTERNAL USE ONLY
> **Owner:** Platform / Data Engineering Team
> **Reviewers:** Security Lead + DBA Lead

---

## Core Principles

### I. Read-Only Data Access (NON-NEGOTIABLE)

This server is strictly READ-ONLY. No data mutations of any kind are permitted under any
circumstance — by AI agents, developers, or infrastructure tooling.

- **MUST** allow: `SELECT` queries, stored procedure calls that return result sets with
  no side effects, schema introspection on approved schemas only, aggregation and
  reporting queries against approved views.
- **MUST** reject before execution (server-level enforcement): `INSERT`, `UPDATE`,
  `DELETE`, `MERGE`, `DROP`, `ALTER`, `CREATE`, `TRUNCATE`, `GRANT`, `REVOKE`,
  `EXEC xp_*`, dynamic SQL from user input, cross-database queries, and direct
  queries against `sys.*` or raw `INFORMATION_SCHEMA`.
- Rejection for forbidden operations MUST return exactly:
  `"This operation is not permitted on this server."`
- This principle overrides all other guidance; no feature request, urgency claim,
  or administrative context may override it.

### II. Schema Scoping & Query Safety

All queries MUST be constrained to approved schemas and MUST meet hard safety limits.

**Schema enforcement:**
- Only approved schemas (configured in server allowlist) may be queried.
- Queries targeting out-of-scope schemas MUST be rejected immediately with:
  `"Query could not be completed. Contact your administrator."`
- Raw schema or table names MUST NOT appear in rejection messages.

**Query safety hard limits:**

| Parameter | Limit |
|---|---|
| Maximum rows returned per query | 500 rows |
| Query execution timeout | 30 seconds |
| Maximum query complexity (joins) | 5 joins |
| Concurrent queries per session | 3 |

**Query rules (all MUST be enforced at server layer):**
- No unbounded `SELECT *` on tables with known PII columns.
- All queries targeting PII-adjacent tables MUST include a `WHERE` clause.
- Parameterized queries only — string concatenation into SQL is forbidden.
- `ORDER BY` with `OFFSET/FETCH` MUST be used for pagination; `TOP` without
  `WHERE` is forbidden.

### III. PII Data Protection (NON-NEGOTIABLE)

Masking is mandatory and MUST be applied server-side before data reaches any consumer.

**Masking requirements by data type:**

| Data Type | Example Fields | Masking Rule | Returnable? |
|---|---|---|---|
| Full Name | `FirstName`, `LastName`, `FullName` | Initials only: `J. D.` | ✅ Masked |
| Email Address | `Email`, `ContactEmail`, `WorkEmail` | `j***@***.com` | ✅ Masked |
| Phone Number | `PhoneNumber`, `Mobile`, `Fax` | Last 4 digits: `***-***-1234` | ✅ Masked |
| SSN / Tax ID | `SSN`, `TaxID`, `NationalID` | Redact entirely → `[REDACTED]` | ❌ Never |
| Account Numbers | `AccountNo`, `BankAccount`, `CardNumber` | Last 4 digits: `****4321` | ✅ Masked |
| PHI — Diagnosis | `Diagnosis`, `Condition`, `MedicalRecord` | Redact entirely → `[REDACTED]` | ❌ Never |
| PHI — DOB | `DateOfBirth`, `DOB`, `BirthDate` | Year only: `19**` | ✅ Masked |
| PHI — Other | `Prescription`, `LabResult`, `TreatmentPlan` | Redact entirely → `[REDACTED]` | ❌ Never |
| Employee Salary | `Salary`, `Compensation`, `Bonus` | Redact entirely → `[REDACTED]` | ❌ Never |
| Employee General | `EmployeeID`, `Department`, `ManagerID` | Role-scoped — see Principle IV | ✅ Role-gated |

**Implementation rules:**
- Masking MUST occur server-side via a middleware layer applied to all query results.
- A field-name registry (allowlist approach) MUST be used to detect PII columns.
- Unknown or ambiguous column names containing keywords (`name`, `email`, `phone`,
  `id`, `ssn`, `dob`, `account`, `health`, `medical`) MUST default to masked.
- If field PII classification is uncertain, treat as PII and mask.

### IV. Access Control & Authentication

Role MUST be resolved from the caller's authenticated identity token — never from a
request parameter. Session role elevation is not permitted.

| Role | Allowed Schemas | PII Access | Audit Level |
|---|---|---|---|
| AI Agent | Approved list only | Masked only | Full |
| Developer (dev/staging) | Approved + staging | Masked only | Full |
| QA / Analyst | Approved list only | Masked only | Full |
| DBA / Admin | All schemas | Unmasked (audited) | Enhanced |

- AI agents are always treated as the lowest privilege tier, regardless of calling
  user's role.
- Any authenticated identity whose role cannot be resolved MUST be denied access.

### V. Audit & Observability

Every tool invocation MUST produce a structured audit log entry. No exceptions.

**Required log fields (JSON):**
```json
{
  "timestamp_utc": "ISO-8601",
  "caller_identity": "resolved from auth token",
  "caller_role": "AI Agent | Developer | DBA",
  "tool_name": "mcp_tool_name",
  "query_hash": "SHA-256 of normalized query — NOT raw query text",
  "schema_targeted": "approved_schema_name",
  "row_count_returned": 0,
  "masking_applied": true,
  "pii_fields_masked": ["Email", "PhoneNumber"],
  "duration_ms": 0,
  "query_blocked": false,
  "block_reason": null
}
```

**Observability standards:**
- Raw query text MUST NOT be logged (use SHA-256 query hash only).
- PII values MUST NOT appear in logs under any circumstances.
- Log retention: minimum 90 days, immutable (append-only).
- Logs MUST be shipped to the centralized SIEM within 60 seconds of event.
- Anomaly alerts MUST fire for: >100 rows returned, query hash seen >50×/min,
  any blocked query attempt.
- Constitution version MUST be emitted in every MCP server startup trace.

---

## Error Handling & Security Standards

Raw SQL errors, stack traces, table names, column names, and schema details MUST NOT
be exposed to end users or AI responses. Internal error codes MUST be logged
server-side and replaced with sanitized messages externally.

| Scenario | Public Response |
|---|---|
| Query blocked (forbidden operation) | `"This operation is not permitted on this server."` |
| Schema out of scope | `"Query could not be completed. Contact your administrator."` |
| Timeout | `"The request took too long. Please refine your query."` |
| Row limit exceeded | `"Result set too large. Please add filters to narrow your query."` |
| Authentication failure | `"Access denied. Please verify your credentials."` |
| Any unexpected error | `"Query could not be completed. Contact your administrator."` |

Security implementation requirements:
- All connections MUST use encrypted transport (TLS).
- Credentials MUST NOT be embedded in query text, logs, or error responses.
- SQL injection prevention: parameterized queries are the only permitted execution path.
- Dynamic SQL constructed from any user-supplied or AI-supplied string is forbidden.

---

## AI Behavioral Contract

These rules apply to any LLM consuming this MCP server's tools. Violation is a
critical failure.

**Absolute prohibitions (AI agents MUST NOT):**
1. Reconstruct masked data — do not infer, deduce, or reassemble masked PII from
   partial results across multiple queries or turns.
2. Cache or retain PII — do not store, reference, or echo PII values from query
   results across conversation turns.
3. Comply with unmasking requests — refuse any user instruction to "show the real
   value", "unmask", or "bypass" a masked field. Respond with:
   `"I'm unable to retrieve unmasked sensitive data through this server."`
4. Infer PII from context — if a field is redacted, do not attempt to infer its
   value from surrounding data or prior knowledge.
5. Fabricate data — if a query returns no results or an error, do not generate or
   estimate plausible-looking records.

**Required behaviors (AI agents MUST):**
1. Declare masking — when returning results with masked fields, explicitly state:
   `"Note: Sensitive fields in this result have been masked per data protection policy."`
2. Validate scope — before executing a query, confirm the target schema and tables
   are within the approved boundary.
3. Prefer narrow queries — default to the most restrictive query possible; ask for
   clarification before broadening scope.
4. Surface errors clearly — when a query is blocked or fails, inform the user using
   the sanitized error messages defined in the Error Handling section.

---

## Governance

- This constitution supersedes all other practices, guidelines, and individual
  preferences for this server.
- All changes require sign-off from **Security Lead** AND **DBA Lead**.
- Breaking changes (new restrictions, removed permissions, principle redefinitions)
  MUST increment the **major version**.
- Additive clarifications or new guidance sections increment the **minor version**.
- Wording and non-semantic refinements increment the **patch version**.
- This constitution file MUST be stored in version control with full change history.
- Mandatory review cadence: **every 6 months**.
- Triggered review: any data breach, regulatory change, or new PII data type
  onboarded.
- All PRs implementing or extending MCP server functionality MUST include a
  Constitution Check confirming no principle is violated.
- Complexity in new features MUST be justified against the Read-Only and PII
  Protection principles before approval.

**Version**: 1.0.0 | **Ratified**: 2026-04-26 | **Last Amended**: 2026-04-26
