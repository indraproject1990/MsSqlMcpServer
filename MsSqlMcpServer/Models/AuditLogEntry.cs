namespace MsSqlMcpServer.Models;

public sealed record AuditLogEntry(
    DateTimeOffset TimestampUtc,
    string CallerIdentity,
    string CallerRole,
    string ToolName,
    string? QueryHash,
    string? SchemaTargeted,
    int RowCountReturned,
    bool MaskingApplied,
    IReadOnlyList<string> PiiFieldsMasked,
    long DurationMs,
    bool QueryBlocked,
    string? BlockReason);
