using Microsoft.Extensions.Configuration;
using MsSqlMcpServer.Models;

namespace MsSqlMcpServer.Services;

public sealed class CallerContextService
{
    private readonly Dictionary<string, CallerRole> _roleMap;

    public CallerContextService(IConfiguration configuration)
    {
        _roleMap = new Dictionary<string, CallerRole>(StringComparer.OrdinalIgnoreCase);
        var section = configuration.GetSection("RoleMap");
        foreach (var child in section.GetChildren())
        {
            if (Enum.TryParse<CallerRole>(child.Value, out var role))
                _roleMap[child.Key] = role;
        }
    }

    /// <summary>
    /// Resolves caller context from a raw identity string (e.g. from MCP request metadata).
    /// Returns null if the identity string is null or empty — callers must deny access in that case.
    /// Role defaults to AIAgent (lowest privilege) when identity is present but unmapped.
    /// </summary>
    public CallerContext? Resolve(string? identity, string? sessionId = null)
    {
        if (string.IsNullOrWhiteSpace(identity))
            return null;

        var role = _roleMap.TryGetValue(identity, out var mapped)
            ? mapped
            : CallerRole.AIAgent;

        return new CallerContext(identity, role, sessionId ?? Guid.NewGuid().ToString());
    }
}
