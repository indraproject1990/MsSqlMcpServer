namespace MsSqlMcpServer.Models;

public sealed record SchemaInfo(IReadOnlyList<string> Schemas);

public sealed record ColumnInfo(
    string TableName,
    string ColumnName,
    string DataType,
    bool IsNullable,
    bool IsPiiSuppressed);

public sealed record TableInfo(
    string SchemaName,
    IReadOnlyList<ColumnInfo> Columns);

public sealed record ColumnStat(
    string ColumnName,
    bool IsPii,
    long? NullCount,
    long? DistinctCount,
    string? MinValue,
    string? MaxValue);

public sealed record SummaryResult(
    string SchemaName,
    string TableName,
    long TotalRowCount,
    IReadOnlyList<ColumnStat> ColumnStats);

public sealed record QueryPlanStep(
    string Operator,
    double EstimatedRows,
    string? IndexUsed,
    string? Warning);

public sealed record QueryPlan(
    double EstimatedTotalCost,
    IReadOnlyList<QueryPlanStep> Steps);

public sealed record SearchIntent(
    string IntentText,
    string? SchemaHint);
