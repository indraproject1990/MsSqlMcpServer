# Data Model: Connection String from Environment Variable

**Feature**: `003-connection-string-env-var`  
**Date**: 2026-04-27

---

## Overview

This feature introduces no new data entities, database tables, or persistent models. It is a configuration wiring change only.

---

## Configuration Model

### Entity: ConnectionString (configuration value — not a database table)

| Property | Source | Type | Notes |
|---|---|---|---|
| `ConnectionStrings:DefaultConnection` | Environment variable `ConnectionStrings__DefaultConnection` (primary) or `appsettings.json` (fallback placeholder) | `string` | Required. Empty/missing triggers startup validation failure. |

### Resolution Order (highest priority last wins in .NET `IConfiguration`)

```
appsettings.json  →  Environment Variables
    (empty)               (real value)
```

---

## Validation Rules

| Rule | When | Outcome |
|---|---|---|
| Connection string must not be null or whitespace | At application startup, after `builder.Build()` | `Console.Error` message + process exits with code `1` |

---

## State Transitions

```
Server Start
    │
    ▼
IConfiguration resolved (appsettings.json + env vars merged)
    │
    ▼
Startup guard checks ConnectionStrings:DefaultConnection
    │
    ├── [Empty / null]  ──▶  FATAL log + exit(1)
    │
    └── [Present]  ──▶  Host starts normally
```

---

## No New Entities

`MsSqlService`, `QueryRequest`, `QueryResult`, and all other domain models are **unchanged**. The only affected runtime value is the configuration string resolved during host startup.
