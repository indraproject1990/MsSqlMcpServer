using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MsSqlMcpServer.Models;

namespace MsSqlMcpServer.Services;

public sealed class AuditService
{
    private readonly ILogger<AuditService> _logger;
    // Sliding-window counter for anomaly detection: queryHash → list of timestamps
    private readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> _hashWindow = new();

    public AuditService(ILogger<AuditService> logger)
    {
        _logger = logger;
    }

    public void LogInvocation(AuditLogEntry entry)
    {
        var json = JsonSerializer.Serialize(entry, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            WriteIndented = false
        });

        _logger.LogInformation("[Audit.ToolInvocation] {AuditEntry}", json);

        if (entry.QueryBlocked)
            _logger.LogWarning("[Audit.Anomaly] Blocked invocation of {ToolName}: {BlockReason}", entry.ToolName, entry.BlockReason);

        if (entry.RowCountReturned > 100)
            _logger.LogWarning("[Audit.Anomaly] High row count ({RowCount}) returned by {ToolName}", entry.RowCountReturned, entry.ToolName);

        if (entry.QueryHash is not null)
            CheckRateAnomaly(entry.QueryHash, entry.ToolName);
    }

    private void CheckRateAnomaly(string queryHash, string toolName)
    {
        var window = _hashWindow.GetOrAdd(queryHash, _ => new Queue<DateTimeOffset>());
        var now = DateTimeOffset.UtcNow;
        lock (window)
        {
            window.Enqueue(now);
            while (window.Count > 0 && (now - window.Peek()).TotalMinutes > 1)
                window.Dequeue();

            if (window.Count > 50)
                _logger.LogError("[Audit.Anomaly] Query hash seen {Count} times in the last minute for tool {ToolName}", window.Count, toolName);
        }
    }

    public static string ComputeQueryHash(string sql)
    {
        var normalised = sql.Trim().ToUpperInvariant();
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(normalised));
        return Convert.ToHexStringLower(bytes);
    }
}
