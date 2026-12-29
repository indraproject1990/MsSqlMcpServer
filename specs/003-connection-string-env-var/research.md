# Research: Connection String from Environment Variable

**Feature**: `003-connection-string-env-var`  
**Date**: 2026-04-27

---

## 1. .NET Configuration Pipeline Precedence

**Decision**: Use the existing `AddEnvironmentVariables()` call in `Program.cs` — no new configuration provider required.

**Rationale**: In .NET's `IConfiguration` system, configuration sources are registered in order and later sources override earlier ones. `Program.cs` already registers sources in this order:
1. `AddJsonFile("appsettings.json")` — lowest priority
2. `AddEnvironmentVariables()` — highest priority (overrides JSON)

This means setting `ConnectionStrings__DefaultConnection` in the environment automatically overrides any value in `appsettings.json` without any code change to the configuration pipeline.

**Alternatives Considered**:
- Adding a dedicated `.env` file loader (e.g., `DotNetEnv`) — rejected; adds a NuGet dependency that is unnecessary since the .NET host already handles env vars natively.
- Reading `Environment.GetEnvironmentVariable()` directly in `MsSqlService` — rejected; bypasses `IConfiguration` and breaks the service's testability with `IConfiguration` mocks.

---

## 2. .NET Double-Underscore Environment Variable Convention

**Decision**: Document and use `ConnectionStrings__DefaultConnection` (two underscores) as the canonical env var name.

**Rationale**: .NET's `EnvironmentVariablesConfigurationProvider` maps double underscores (`__`) to configuration hierarchy separators (`:`). The connection string key `ConnectionStrings:DefaultConnection` therefore maps directly to the environment variable `ConnectionStrings__DefaultConnection`. This is a first-class .NET convention requiring no custom code.

**Alternatives Considered**:
- Custom prefix-based env var (e.g., `MSSQL_MCP_CONNECTION_STRING`) — rejected; requires custom mapping code and deviates from standard .NET patterns that all tooling (Azure, Kubernetes, Octopus Deploy) already supports.

---

## 3. Startup Validation Pattern

**Decision**: Add an explicit null/empty guard in `Program.cs` immediately after `builder.Build()`, before `app.RunAsync()`.

**Rationale**: `SqlConnection` with a null or empty connection string throws a generic `ArgumentException` or `InvalidOperationException` at query time — not at startup. This makes the failure mode obscure and slow to diagnose. A startup guard provides a fast-fail with a clear error message pointing to the missing environment variable.

**Implementation Pattern**:
```csharp
var connectionString = app.Services.GetRequiredService<IConfiguration>()
    .GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine(
        "FATAL: Connection string is not configured. " +
        "Set the 'ConnectionStrings__DefaultConnection' environment variable.");
    return 1;
}
```

**Alternatives Considered**:
- Validating inside `MsSqlService.CreateConnection()` — rejected; fails at first query call, not at startup, and spreads validation logic away from the composition root.
- Using `IOptions<>` validation with `ValidateOnStart()` — rejected; connection strings are not bound as `IOptions<>` in this project and the change would be disproportionate to the scope.

---

## 4. Removing Credentials from appsettings.json

**Decision**: Replace the `DefaultConnection` value with an empty string. Remove the `environmentVariables` documentation section.

**Rationale**: An empty string signals "not configured here" and causes the startup guard to fire if no env var is set. A placeholder like `"<SET_VIA_ENV>"` could cause confusing SQL client errors if accidentally used. The `environmentVariables` section in `appsettings.json` is not a recognized .NET configuration section — it has no runtime effect and misleads developers into thinking it sets environment variables.

**Alternatives Considered**:
- Keep a localhost developer connection string as default — rejected; any hardcoded server address, username, or password is a security risk in a committed file.
- Use `appsettings.Development.json` for local credentials — noted as a developer guidance item in `quickstart.md`; credentials in that file are acceptable if it is `.gitignore`d.

---

## 5. Test Strategy for Startup Validation

**Decision**: Test the validation guard via unit/integration test that builds the host with an empty `ConnectionStrings:DefaultConnection` and asserts the expected error + non-zero exit.

**Rationale**: The guard is a single conditional at the composition root. A focused test that wires a test `IConfiguration` with an empty connection string and verifies the guard output is sufficient. No end-to-end SQL Server connection is needed.

**Alternatives Considered**:
- Manual testing only — rejected; the spec includes a success criterion that all existing tests pass, implying CI coverage is expected.
