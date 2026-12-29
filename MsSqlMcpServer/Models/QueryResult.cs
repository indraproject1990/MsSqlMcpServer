namespace MsSqlMcpServer.Models;

public sealed record QueryResult(
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows,
    int RowCount,
    bool MaskingApplied,
    IReadOnlyList<string> MaskedFields,
    string? MaskingNote);
