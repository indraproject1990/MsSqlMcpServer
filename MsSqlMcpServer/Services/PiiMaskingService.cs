using Microsoft.Extensions.Options;
using MsSqlMcpServer.Models;

namespace MsSqlMcpServer.Services;

public enum PiiCategory { None, Redact, MaskName, MaskEmail, MaskPhone, MaskAccount, MaskDob, RoleGated }

public sealed record MaskingResult(
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows,
    bool MaskingApplied,
    IReadOnlyList<string> MaskedFields);

public sealed record PiiFieldRegistryOptions
{
    public string[] Redact { get; init; } = [];
    public string[] MaskName { get; init; } = [];
    public string[] MaskEmail { get; init; } = [];
    public string[] MaskPhone { get; init; } = [];
    public string[] MaskAccount { get; init; } = [];
    public string[] MaskDob { get; init; } = [];
    public string[] RoleGated { get; init; } = [];
    public string[] KeywordFallbackPatterns { get; init; } = [];
}

public sealed class PiiMaskingService
{
    private readonly PiiFieldRegistryOptions _registry;

    public PiiMaskingService(IOptions<PiiFieldRegistryOptions> registry)
    {
        _registry = registry.Value;
    }

    public PiiCategory GetCategory(string columnName)
    {
        if (Contains(_registry.Redact, columnName)) return PiiCategory.Redact;
        if (Contains(_registry.MaskName, columnName)) return PiiCategory.MaskName;
        if (Contains(_registry.MaskEmail, columnName)) return PiiCategory.MaskEmail;
        if (Contains(_registry.MaskPhone, columnName)) return PiiCategory.MaskPhone;
        if (Contains(_registry.MaskAccount, columnName)) return PiiCategory.MaskAccount;
        if (Contains(_registry.MaskDob, columnName)) return PiiCategory.MaskDob;
        if (Contains(_registry.RoleGated, columnName)) return PiiCategory.RoleGated;

        // Keyword fallback
        var lower = columnName.ToLowerInvariant();
        foreach (var pattern in _registry.KeywordFallbackPatterns)
        {
            if (lower.Contains(pattern, StringComparison.OrdinalIgnoreCase))
                return PiiCategory.MaskName; // safe default: mask as name
        }

        return PiiCategory.None;
    }

    public bool IsPiiField(string columnName) => GetCategory(columnName) != PiiCategory.None;

    public MaskingResult Mask(IEnumerable<dynamic> rows)
    {
        var maskedFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<IReadOnlyDictionary<string, object?>>();

        foreach (var row in rows)
        {
            var dict = (IDictionary<string, object>)row;
            var masked = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

            foreach (var kvp in dict)
            {
                var category = GetCategory(kvp.Key);
                if (category == PiiCategory.None)
                {
                    masked[kvp.Key] = kvp.Value;
                }
                else
                {
                    masked[kvp.Key] = ApplyMask(category, kvp.Value?.ToString());
                    maskedFields.Add(kvp.Key);
                }
            }

            result.Add(masked);
        }

        bool applied = maskedFields.Count > 0;
        return new MaskingResult(result, applied, [.. maskedFields]);
    }

    private static object? ApplyMask(PiiCategory category, string? raw) => category switch
    {
        PiiCategory.Redact => "[REDACTED]",
        PiiCategory.MaskName => MaskName(raw),
        PiiCategory.MaskEmail => MaskEmail(raw),
        PiiCategory.MaskPhone => MaskPhone(raw),
        PiiCategory.MaskAccount => MaskAccount(raw),
        PiiCategory.MaskDob => MaskDob(raw),
        PiiCategory.RoleGated => "[ROLE-GATED]",
        _ => raw
    };

    private static string MaskName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "[MASKED]";
        var parts = value.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(". ", parts.Select(p => p[0].ToString().ToUpper())) + ".";
    }

    private static string MaskEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "[MASKED]";
        var atIdx = value.IndexOf('@');
        if (atIdx <= 0) return "[MASKED]";
        var domainParts = value[(atIdx + 1)..].Split('.');
        var maskedDomain = string.Join(".", domainParts.Select((p, i) => i < domainParts.Length - 1 ? "***" : p));
        return $"{value[0]}***@{maskedDomain}";
    }

    private static string MaskPhone(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "[MASKED]";
        var digits = new string(value.Where(char.IsDigit).ToArray());
        if (digits.Length < 4) return "***-***-****";
        return $"***-***-{digits[^4..]}";
    }

    private static string MaskAccount(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "[MASKED]";
        var digits = new string(value.Where(char.IsLetterOrDigit).ToArray());
        if (digits.Length < 4) return "****";
        return $"****{digits[^4..]}";
    }

    private static string MaskDob(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "[MASKED]";
        if (DateTime.TryParse(value, out var dt))
            return $"{dt.Year / 10 * 10}**";
        // Try to extract 4-digit year
        var yearMatch = System.Text.RegularExpressions.Regex.Match(value, @"\b(\d{4})\b");
        if (yearMatch.Success)
        {
            int year = int.Parse(yearMatch.Value);
            return $"{year / 10 * 10}**";
        }
        return "[MASKED]";
    }

    private static bool Contains(string[] registry, string columnName) =>
        registry.Any(r => r.Equals(columnName, StringComparison.OrdinalIgnoreCase));
}
