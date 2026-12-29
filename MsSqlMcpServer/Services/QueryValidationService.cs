using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using MsSqlMcpServer.Models;

namespace MsSqlMcpServer.Services;

public sealed record ValidationResult(bool IsValid, string? BlockReason);

public sealed record QueryLimitsOptions
{
    public int MaxRows { get; init; } = 500;
    public int TimeoutSeconds { get; init; } = 30;
    public int MaxJoins { get; init; } = 5;
    public int MaxConcurrentQueriesPerSession { get; init; } = 3;
}

public sealed class QueryValidationService
{
    private static readonly string[] ForbiddenKeywords =
    [
        "INSERT", "UPDATE", "DELETE", "MERGE", "DROP", "ALTER", "CREATE",
        "TRUNCATE", "GRANT", "REVOKE", "EXEC", "EXECUTE", "XP_", "SP_"
    ];

    private static readonly Regex SelectStarPattern =
        new(@"\bSELECT\s+\*\s+FROM\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex JoinPattern =
        new(@"\bJOIN\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly QueryLimitsOptions _limits;
    private readonly PiiMaskingService _piiMasking;

    public QueryValidationService(IOptions<QueryLimitsOptions> limits, PiiMaskingService piiMasking)
    {
        _limits = limits.Value;
        _piiMasking = piiMasking;
    }

    public ValidationResult Validate(string sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
            return new(false, "Query cannot be empty.");

        var normalised = sql.Trim();

        // Must start with SELECT (after stripping SET SHOWPLAN prefix)
        var queryPart = normalised;
        if (!queryPart.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) &&
            !queryPart.StartsWith("WITH", StringComparison.OrdinalIgnoreCase))
            return new(false, "Only SELECT queries are permitted.");

        // Forbidden keyword scan (whole-word boundary)
        foreach (var keyword in ForbiddenKeywords)
        {
            var pattern = $@"\b{Regex.Escape(keyword)}\b";
            if (Regex.IsMatch(normalised, pattern, RegexOptions.IgnoreCase))
                return new(false, $"Forbidden keyword detected.");
        }

        // Join count
        int joinCount = JoinPattern.Matches(normalised).Count;
        if (joinCount > _limits.MaxJoins)
            return new(false, $"Query exceeds maximum allowed joins ({_limits.MaxJoins}).");

        // SELECT * check — blocked when query appears to target a table
        if (SelectStarPattern.IsMatch(normalised))
            return new(false, "Unbounded SELECT * is not permitted.");

        return new(true, null);
    }
}
