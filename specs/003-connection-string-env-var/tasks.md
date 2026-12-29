# Tasks: Connection String from Environment Variable

**Input**: Design documents from `specs/003-connection-string-env-var/`
**Prerequisites**: plan.md ✓, spec.md ✓, research.md ✓, data-model.md ✓, quickstart.md ✓

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (US1, US2, US3)
- Exact file paths are included in every description

---

## Phase 1: Setup

**Purpose**: Confirm project prerequisites and environment before making changes.

- [x] T001 Verify `AddEnvironmentVariables()` is present and ordered after `AddJsonFile` in `MsSqlMcpServer/Program.cs` (read-only check — no change expected; confirms FR-005)

**Checkpoint**: Configuration pipeline confirmed correct — env var override already wired

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: No new shared infrastructure is required for this feature. The existing `IConfiguration` pipeline in `MsSqlMcpServer/Program.cs` and `MsSqlService.cs` are unchanged.

> This phase is intentionally empty. `MsSqlService.CreateConnection()` already reads from `IConfiguration.GetConnectionString("DefaultConnection")` — no foundational changes are needed.

**Checkpoint**: Foundation confirmed — user story implementation can begin

---

## Phase 3: User Story 1 — Secure Connection via Environment Variable (Priority: P1) 🎯 MVP

**Goal**: The server resolves its SQL Server connection string from `ConnectionStrings__DefaultConnection` environment variable, with no credentials required in any config file.

**Independent Test**: Set `$env:ConnectionStrings__DefaultConnection` to a valid connection string, start the server with `appsettings.json` containing an empty `DefaultConnection`, and confirm the server starts and MCP tools respond correctly.

### Implementation for User Story 1

- [x] T002 [US1] Confirm `MsSqlMcpServer/appsettings.json` `DefaultConnection` will be empty string after US2 change; read `MsSqlMcpServer/Services/MsSqlService.cs` to verify `GetConnectionString("DefaultConnection")` — no code change to this file (read-only verification)
- [x] T003 [US1] Document the `ConnectionStrings__DefaultConnection` env var in `MsSqlMcpServer/appsettings.json` as a comment alongside the empty `DefaultConnection` value (coordinated with T004 below)

**Checkpoint**: US1 is satisfied by the combination of T004 (empty appsettings) + existing `AddEnvironmentVariables()` — independently testable by setting the env var

---

## Phase 4: User Story 2 — Remove Hardcoded Credentials (Priority: P2)

**Goal**: `appsettings.json` contains no real server address, username, or password.

**Independent Test**: Inspect `MsSqlMcpServer/appsettings.json` — `DefaultConnection` is an empty string; no IP, username, or password is present anywhere in the file.

### Implementation for User Story 2

- [x] T004 [US2] In `MsSqlMcpServer/appsettings.json`: replace the `DefaultConnection` value with `""` and add an inline comment `// Set via environment variable: ConnectionStrings__DefaultConnection`; remove the `environmentVariables` section entirely (it is a non-functional documentation artifact with no .NET runtime effect)

**Checkpoint**: No credentials in `appsettings.json` — repository is safe to share

---

## Phase 5: User Story 3 — Fail-Fast on Missing Connection String (Priority: P3)

**Goal**: The server exits within 5 seconds at startup with a descriptive error if `ConnectionStrings:DefaultConnection` is absent from all configuration sources.

**Independent Test**: Remove the env var and leave `DefaultConnection` empty; start the server and confirm it writes `FATAL: Connection string is not configured. Set the 'ConnectionStrings__DefaultConnection' environment variable.` to stderr and exits with code `1`.

### Implementation for User Story 3

- [x] T005 [US3] In `MsSqlMcpServer/Program.cs`: after `var app = builder.Build();` and before `app.RunAsync()`, add a startup validation guard that reads `IConfiguration.GetConnectionString("DefaultConnection")`, writes the FATAL message to `Console.Error` and returns `1` if the value is null or whitespace
- [x] T006 [P] [US3] Create `MsSqlMcpServer.Tests/Services/StartupValidationTests.cs`: add xUnit tests verifying (a) guard does NOT fire when a valid connection string is present in configuration, (b) guard fires and produces the expected error message when connection string is absent

**Checkpoint**: Server fails fast — all three user stories are now independently functional

---

## Phase 6: Polish & Cross-Cutting Concerns

**Purpose**: Verify the full picture, run tests, ensure documentation is consistent.

- [x] T007 [P] Run `dotnet test MsSqlMcpServer.Tests` from repository root and confirm all pre-existing tests still pass with zero regressions
- [x] T008 [P] Review `MsSqlMcpServer/Properties/launchSettings.json` — if it contains `ConnectionStrings__DefaultConnection` pointing to real credentials, replace with a placeholder; if absent, add an empty placeholder entry with a comment directing developers to `specs/003-connection-string-env-var/quickstart.md`
- [x] T009 Validate the full quickstart scenario from `specs/003-connection-string-env-var/quickstart.md`: set env var, start server, confirm `MCP Server Constitution v1.0.0 loaded` in log output

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: No dependencies — start immediately
- **Foundational (Phase 2)**: N/A for this feature
- **US1 (Phase 3)**: Depends on Phase 1
- **US2 (Phase 4)**: Depends on Phase 1; T004 is a prerequisite for T003 (both touch `appsettings.json` — execute T004 first, then T003)
- **US3 (Phase 5)**: Depends on Phase 1; T005 and T006 can begin after T001
- **Polish (Phase 6)**: Depends on T004 (US2) and T005 (US3)

### User Story Dependencies

| Story | Depends On | Can Start After |
|---|---|---|
| US1 (P1) | Phase 1 | T001 |
| US2 (P2) | Phase 1 | T001 |
| US3 (P3) | Phase 1 | T001 |
| Polish | US2 + US3 complete | T004, T005, T006 |

### Parallel Opportunities

- T005 and T006 (US3 implementation + test) can be worked in parallel (different files: `Program.cs` vs. `StartupValidationTests.cs`)
- T007 and T008 in Polish phase are independent of each other

---

## Parallel Example: US3 Phase

```
T001 (verify) → T005 (Program.cs guard)
             ↘
               → T006 (StartupValidationTests.cs)  [parallel with T005]
                     ↓
               T007 (run all tests)
```

---

## Implementation Strategy

### MVP Scope (US1 + US2 only — just T001–T004)

Implement US1 and US2 first: empty out `appsettings.json` credentials and rely on the existing env var pipeline. The server already works correctly if the env var is set. This is a deployable increment.

### Full Scope (add US3 — T005–T009)

Add the startup guard and its test to harden the failure mode. Run polish tasks to confirm no regressions.

---

## Summary

| Metric | Value |
|---|---|
| Total tasks | 9 |
| US1 tasks | 2 (T002, T003) |
| US2 tasks | 1 (T004) |
| US3 tasks | 2 (T005, T006) |
| Polish tasks | 3 (T007, T008, T009) |
| Parallelizable tasks | T002/T003 (different concerns), T005/T006, T007/T008 |
| Files changed | `appsettings.json`, `Program.cs`, `launchSettings.json` (optional), `StartupValidationTests.cs` (new) |
| New NuGet packages | None |
| Constitution violations | None — configuration-only change |
| Suggested MVP | US1 + US2 (T001–T004) — removes credentials, env var already works |
