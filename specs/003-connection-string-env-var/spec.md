# Feature Specification: Connection String from Environment Variable

**Feature Branch**: `003-connection-string-env-var`  
**Created**: 2026-04-27  
**Status**: Draft  
**Input**: User description: "Modify code to get the Connection string from environmentVariables"

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Secure Connection via Environment Variable (Priority: P1)

As a system operator or DevOps engineer, I want the MCP server to read its SQL Server connection string from an environment variable so that sensitive credentials are never stored in configuration files committed to source control.

**Why this priority**: Hardcoded credentials in `appsettings.json` are a security risk. This is the primary goal of the feature.

**Independent Test**: Set the `ConnectionStrings__DefaultConnection` environment variable to a valid SQL Server connection string, start the server without any connection string in `appsettings.json`, and confirm the server connects successfully and returns query results.

**Acceptance Scenarios**:

1. **Given** the environment variable `ConnectionStrings__DefaultConnection` is set to a valid connection string, **When** the MCP server starts, **Then** it uses that connection string to connect to SQL Server.
2. **Given** the environment variable `ConnectionStrings__DefaultConnection` is set, **When** `appsettings.json` also contains a `DefaultConnection` value, **Then** the environment variable takes precedence.
3. **Given** neither the environment variable nor a fallback is set, **When** the server starts, **Then** it fails with a clear, descriptive error message identifying the missing configuration.

---

### User Story 2 - Remove Hardcoded Credentials from Config File (Priority: P2)

As a developer, I want `appsettings.json` to no longer contain a real connection string with credentials so that the repository is safe to share and review without exposing sensitive data.

**Why this priority**: Directly supports secure secret management and reduces the risk of credential leakage.

**Independent Test**: Inspect `appsettings.json` after the change; confirm no real server address, username, or password is present. Replace with a placeholder comment or empty value.

**Acceptance Scenarios**:

1. **Given** the updated codebase, **When** `appsettings.json` is inspected, **Then** it contains no real server credentials (IP, username, password).
2. **Given** the updated `appsettings.json`, **When** a developer clones the repository, **Then** they receive clear guidance (via comment or README) on how to configure the connection string via environment variable.

---

### User Story 3 - Fail-Fast on Missing Connection String (Priority: P3)

As a system operator, I want the server to fail immediately at startup with a meaningful error if no connection string is available, rather than failing silently at query time.

**Why this priority**: Early failure with a clear message reduces debugging time.

**Independent Test**: Start the server with no `ConnectionStrings__DefaultConnection` environment variable and no value in `appsettings.json`; confirm the application exits with a descriptive error before accepting any requests.

**Acceptance Scenarios**:

1. **Given** no connection string is configured anywhere, **When** the server starts, **Then** it exits with an error message clearly stating that `ConnectionStrings__DefaultConnection` is required.

---

### Edge Cases

- What happens when the environment variable is set to an empty string?
- How does the system behave when the environment variable contains a malformed connection string?
- What if the environment variable is set but the SQL Server is unreachable at startup?

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The server MUST read the SQL Server connection string from the `ConnectionStrings__DefaultConnection` environment variable (using .NET's standard `ConnectionStrings:DefaultConnection` configuration key mapped from environment variables via double-underscore convention).
- **FR-002**: The environment variable MUST take precedence over any value defined in `appsettings.json`.
- **FR-003**: `appsettings.json` MUST NOT contain real server credentials; any `DefaultConnection` value in that file MUST be replaced with an empty string or a placeholder comment.
- **FR-004**: If no connection string is available at startup (neither from environment variable nor from config file), the server MUST fail fast with a descriptive error message.
- **FR-005**: The existing `AddEnvironmentVariables()` call in `Program.cs` MUST be preserved and confirmed as the mechanism that enables environment variable override.
- **FR-006**: Any custom `environmentVariables` section in `appsettings.json` that does not serve a .NET configuration purpose MUST be removed or clearly documented as non-functional.

### Key Entities

- **Configuration Pipeline**: The ordered chain of configuration sources (`appsettings.json` → environment variables) used to resolve the connection string at startup.
- **Connection String**: The `ConnectionStrings:DefaultConnection` value consumed by `MsSqlService` to open SQL Server connections.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: The server connects to SQL Server successfully when only the environment variable is set and `appsettings.json` contains no credentials.
- **SC-002**: No real SQL Server credentials (IP address, username, password) appear in any file committed to the repository.
- **SC-003**: The server produces a descriptive startup error within 5 seconds when the connection string is absent from all sources.
- **SC-004**: All existing tests pass without modification after the change.

## Assumptions

- The .NET `AddEnvironmentVariables()` call already present in `Program.cs` satisfies the environment variable loading requirement; no additional configuration provider is needed.
- The double-underscore convention (`ConnectionStrings__DefaultConnection`) is the standard way to set nested configuration keys via environment variables in .NET, and this convention is already understood by the team.
- The `environmentVariables` section visible in `appsettings.json` is a documentation artifact, not a functional .NET configuration section; it has no effect at runtime.
- The change is limited to configuration wiring and `appsettings.json` cleanup; no changes to `MsSqlService.cs` connection string consumption logic are required unless a startup validation guard is added.
- Local development will use a `.env` file, IDE launch profile environment variables, or `appsettings.Development.json` to supply the connection string without committing credentials.
