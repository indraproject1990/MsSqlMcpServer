using System.Xml.Linq;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using MsSqlMcpServer.Models;
using System.Data;

namespace MsSqlMcpServer.Services;

public class MsSqlService
{
    private readonly IConfiguration _configuration;
    private readonly QueryLimitsOptions _limits;

    public MsSqlService(IConfiguration configuration, IOptions<QueryLimitsOptions> limits)
    {
        _configuration = configuration;
        _limits = limits.Value;
    }

    private IDbConnection CreateConnection()
    {
        var cs = _configuration.GetConnectionString("DefaultConnection");
        return new SqlConnection(cs);
    }

    public async Task<IEnumerable<dynamic>> GetTablesAsync()
    {
        using var connection = CreateConnection();
        const string sql = @"
            SELECT TABLE_SCHEMA, TABLE_NAME
            FROM INFORMATION_SCHEMA.TABLES
            WHERE TABLE_TYPE = 'BASE TABLE'
            ORDER BY TABLE_SCHEMA, TABLE_NAME";
        return await connection.QueryAsync(sql);
    }

    public async Task<IEnumerable<dynamic>> ExecuteQueryAsync(
        QueryRequest request,
        CancellationToken ct = default)
    {
        using var connection = CreateConnection();
        var parameters = new DynamicParameters();
        foreach (var (key, value) in request.Parameters)
            parameters.Add(key, value);

        var cmd = new CommandDefinition(
            request.Sql,
            parameters,
            commandTimeout: _limits.TimeoutSeconds,
            cancellationToken: ct);

        return await connection.QueryAsync(cmd);
    }

    public async Task<IEnumerable<ColumnInfo>> GetSchemaColumnsAsync(string schemaName)
    {
        using var connection = CreateConnection();
        const string sql = @"
            SELECT TABLE_NAME, COLUMN_NAME, DATA_TYPE,
                   CASE IS_NULLABLE WHEN 'YES' THEN 1 ELSE 0 END AS IsNullable
            FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_SCHEMA = @schemaName
            ORDER BY TABLE_NAME, ORDINAL_POSITION";

        var rows = await connection.QueryAsync(sql, new { schemaName });
        return rows.Select(r => new ColumnInfo(
            TableName: (string)r.TABLE_NAME,
            ColumnName: (string)r.COLUMN_NAME,
            DataType: (string)r.DATA_TYPE,
            IsNullable: (int)r.IsNullable == 1,
            IsPiiSuppressed: false));
    }

    public async Task<bool> TableExistsAsync(string schemaName, string tableName)
    {
        using var connection = CreateConnection();
        const string sql = @"
            SELECT COUNT(1) FROM INFORMATION_SCHEMA.TABLES
            WHERE TABLE_SCHEMA = @schemaName AND TABLE_NAME = @tableName
              AND TABLE_TYPE = 'BASE TABLE'";
        var count = await connection.ExecuteScalarAsync<int>(sql, new { schemaName, tableName });
        return count > 0;
    }

    public async Task<SummaryResult> GetSummaryAsync(string schemaName, string tableName)
    {
        using var connection = CreateConnection();

        var columns = await GetSchemaColumnsAsync(schemaName);
        var tableColumns = columns.Where(c =>
            c.TableName.Equals(tableName, StringComparison.OrdinalIgnoreCase)).ToList();

        var totalRows = await connection.ExecuteScalarAsync<long>(
            $"SELECT COUNT_BIG(1) FROM [{schemaName}].[{tableName}]");

        var stats = new List<ColumnStat>();
        foreach (var col in tableColumns)
        {
            var colName = col.ColumnName;
            var q = $@"
                SELECT
                    SUM(CASE WHEN [{colName}] IS NULL THEN 1 ELSE 0 END) AS NullCount,
                    COUNT(DISTINCT [{colName}]) AS DistinctCount,
                    CAST(MIN([{colName}]) AS NVARCHAR(200)) AS MinValue,
                    CAST(MAX([{colName}]) AS NVARCHAR(200)) AS MaxValue
                FROM [{schemaName}].[{tableName}]";
            try
            {
                var row = await connection.QuerySingleAsync(q);
                stats.Add(new ColumnStat(colName, false,
                    (long?)row.NullCount, (long?)row.DistinctCount,
                    (string?)row.MinValue, (string?)row.MaxValue));
            }
            catch
            {
                stats.Add(new ColumnStat(colName, false, null, null, null, null));
            }
        }

        return new SummaryResult(schemaName, tableName, totalRows, stats);
    }

    public async Task<QueryPlan> GetQueryPlanAsync(QueryRequest request)
    {
        using var conn = (SqlConnection)CreateConnection();
        await conn.OpenAsync();

        await using (var setOn = conn.CreateCommand())
        {
            setOn.CommandText = "SET SHOWPLAN_XML ON";
            await setOn.ExecuteNonQueryAsync();
        }

        string planXml;
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = request.Sql;
            foreach (var (key, value) in request.Parameters)
                cmd.Parameters.AddWithValue(key, value ?? DBNull.Value);
            cmd.CommandTimeout = _limits.TimeoutSeconds;

            await using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            planXml = reader.GetString(0);
        }

        await using (var setOff = conn.CreateCommand())
        {
            setOff.CommandText = "SET SHOWPLAN_XML OFF";
            await setOff.ExecuteNonQueryAsync();
        }

        return ParsePlan(planXml);
    }

    private static QueryPlan ParsePlan(string xml)
    {
        var doc = XDocument.Parse(xml);
        XNamespace ns = "http://schemas.microsoft.com/sqlserver/2004/07/showplan";

        double totalCost = 0;
        var stmt = doc.Descendants(ns + "StmtSimple").FirstOrDefault();
        if (stmt != null && double.TryParse(stmt.Attribute("StatementSubTreeCost")?.Value,
            System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out var c))
            totalCost = c;

        var steps = doc.Descendants(ns + "RelOp")
            .Select(op =>
            {
                double.TryParse(op.Attribute("EstimateRows")?.Value,
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture, out var rows);
                var physOp = op.Attribute("PhysicalOp")?.Value
                          ?? op.Attribute("LogicalOp")?.Value ?? "Unknown";
                var indexScan = op.Descendants(ns + "IndexScan").FirstOrDefault()
                             ?? op.Descendants(ns + "IndexSeek").FirstOrDefault();
                var indexName = indexScan?.Element(ns + "Object")?.Attribute("Index")?.Value;
                var warning = op.Descendants(ns + "Warnings").FirstOrDefault()
                               ?.Attribute("NoJoinPredicate")?.Value == "1"
                    ? "No join predicate" : null;
                return new QueryPlanStep(physOp, rows, indexName, warning);
            })
            .ToList();

        return new QueryPlan(totalCost, steps);
    }
}

