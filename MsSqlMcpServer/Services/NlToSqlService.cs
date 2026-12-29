using System.Text.RegularExpressions;
using MsSqlMcpServer.Models;

namespace MsSqlMcpServer.Services;

public sealed record TranslationResult(
    QueryRequest? Request,
    bool IsAmbiguous,
    bool IsMutationBlocked,
    string? ClarificationMessage);

public static class NlToSqlService
{
    private static readonly string[] MutationKeywords =
        ["delete", "remove", "drop", "update", "insert", "create", "alter", "truncate", "merge"];

    public static TranslationResult Translate(SearchIntent intent, IReadOnlyList<string> allowedSchemas)
    {
        var text = intent.IntentText.Trim();

        // Block mutation intent
        var lower = text.ToLowerInvariant();
        if (MutationKeywords.Any(k => lower.Contains(k)))
            return new TranslationResult(null, false, true, null);

        // Resolve schema and table
        var (schemaName, tableName, parseError) = ResolveSchemaTable(text, intent.SchemaHint, allowedSchemas);
        if (parseError is not null)
            return new TranslationResult(null, true, false, parseError);

        // Extract filter predicates
        var (conditions, parameters) = ExtractPredicates(text);

        // Build SELECT with mandatory WHERE if PII-adjacent columns might be targeted
        var whereClause = conditions.Count > 0
            ? "WHERE " + string.Join(" AND ", conditions)
            : "WHERE 1=1";

        var sql = $"SELECT TOP 500 * FROM [{schemaName}].[{tableName}] {whereClause} ORDER BY (SELECT NULL)";

        return new TranslationResult(
            new QueryRequest(sql, parameters, schemaName),
            false, false, null);
    }

    private static (string? schema, string? table, string? error) ResolveSchemaTable(
        string text, string? schemaHint, IReadOnlyList<string> allowedSchemas)
    {
        // Pattern: "in [schema.]table" or "from [schema.]table"
        var match = Regex.Match(text,
            @"\b(?:in|from)\s+(\w+)(?:\.(\w+))?",
            RegexOptions.IgnoreCase);

        string? schema = null;
        string? table = null;

        if (match.Success)
        {
            if (match.Groups[2].Success)
            {
                schema = match.Groups[1].Value;
                table = match.Groups[2].Value;
            }
            else
            {
                // Single token — could be schema or table
                var token = match.Groups[1].Value;
                if (allowedSchemas.Contains(token, StringComparer.OrdinalIgnoreCase))
                    schema = token;
                else
                    table = token;
            }
        }

        if (schema is null)
        {
            if (schemaHint is not null)
                schema = schemaHint;
            else if (allowedSchemas.Count == 1)
                schema = allowedSchemas[0];
        }

        if (schema is null && table is null)
            return (null, null, "Could not identify a schema or table from the request. Please specify the schema and table name, e.g. 'find records in schema.Table where ...'.");

        if (table is null)
            return (null, null, $"Schema '{schema}' was identified but no table was specified. Please include the table name.");

        if (schema is null)
            return (null, null, $"Table '{table}' was identified but the schema is ambiguous. Please specify the schema name.");

        return (schema, table, null);
    }

    private static (List<string> conditions, Dictionary<string, object?> parameters) ExtractPredicates(string text)
    {
        var conditions = new List<string>();
        var parameters = new Dictionary<string, object?>();
        int paramIndex = 0;

        // Equality: "where/when <field> is <value>"
        foreach (Match m in Regex.Matches(text,
            @"\b(\w+)\s+is\s+['""]?([^'"".,\s]+)['""]?",
            RegexOptions.IgnoreCase))
        {
            var field = m.Groups[1].Value;
            var value = m.Groups[2].Value;
            if (string.Equals(field, "where", StringComparison.OrdinalIgnoreCase)) continue;
            var pName = $"p{paramIndex++}";
            conditions.Add($"[{field}] = @{pName}");
            parameters[pName] = value;
        }

        // Greater-than: "<field> greater than <value>" / "<field> > <value>"
        foreach (Match m in Regex.Matches(text,
            @"\b(\w+)\s+(?:greater than|>)\s+['""]?([^'"".,\s]+)['""]?",
            RegexOptions.IgnoreCase))
        {
            var pName = $"p{paramIndex++}";
            conditions.Add($"[{m.Groups[1].Value}] > @{pName}");
            parameters[pName] = m.Groups[2].Value;
        }

        // Less-than: "<field> less than <value>"
        foreach (Match m in Regex.Matches(text,
            @"\b(\w+)\s+(?:less than|<)\s+['""]?([^'"".,\s]+)['""]?",
            RegexOptions.IgnoreCase))
        {
            var pName = $"p{paramIndex++}";
            conditions.Add($"[{m.Groups[1].Value}] < @{pName}");
            parameters[pName] = m.Groups[2].Value;
        }

        // Contains: "<field> contains <value>"
        foreach (Match m in Regex.Matches(text,
            @"\b(\w+)\s+contains\s+['""]?([^'"".,\s]+)['""]?",
            RegexOptions.IgnoreCase))
        {
            var pName = $"p{paramIndex++}";
            conditions.Add($"[{m.Groups[1].Value}] LIKE @{pName}");
            parameters[pName] = $"%{m.Groups[2].Value}%";
        }

        return (conditions, parameters);
    }
}
