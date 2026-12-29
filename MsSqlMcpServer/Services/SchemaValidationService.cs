using Microsoft.Extensions.Configuration;
using MsSqlMcpServer.Models;

namespace MsSqlMcpServer.Services;

public sealed class SchemaValidationService
{
    private readonly Dictionary<string, IReadOnlyList<string>> _allowedSchemas;

    public SchemaValidationService(IConfiguration configuration)
    {
        _allowedSchemas = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        var section = configuration.GetSection("AllowedSchemas");
        foreach (var role in Enum.GetNames<CallerRole>())
        {
            var schemas = section.GetSection(role).Get<string[]>() ?? [];
            _allowedSchemas[role] = schemas;
        }
    }

    public bool IsApproved(string schemaName, CallerRole role)
    {
        var allowed = GetAllowed(role);
        return allowed.Contains("*") ||
               allowed.Any(s => s.Equals(schemaName, StringComparison.OrdinalIgnoreCase));
    }

    public IReadOnlyList<string> GetAllowed(CallerRole role)
    {
        if (_allowedSchemas.TryGetValue(role.ToString(), out var list))
            return list;
        // Unknown role defaults to AIAgent permissions (lowest privilege)
        return _allowedSchemas.TryGetValue(nameof(CallerRole.AIAgent), out var fallback)
            ? fallback
            : [];
    }
}
