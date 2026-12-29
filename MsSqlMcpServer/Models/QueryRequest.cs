namespace MsSqlMcpServer.Models;

public sealed record QueryRequest(
    string Sql,
    Dictionary<string, object?> Parameters,
    string SchemaName);
