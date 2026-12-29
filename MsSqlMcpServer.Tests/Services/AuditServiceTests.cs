using Microsoft.Extensions.Logging.Abstractions;
using MsSqlMcpServer.Services;

namespace MsSqlMcpServer.Tests.Services;

public class AuditServiceTests
{
    private static AuditService BuildService() =>
        new AuditService(NullLogger<AuditService>.Instance);

    [Fact]
    public void ComputeQueryHash_IsConsistent()
    {
        var hash1 = AuditService.ComputeQueryHash("SELECT Id FROM Orders");
        var hash2 = AuditService.ComputeQueryHash("SELECT Id FROM Orders");
        Assert.Equal(hash1, hash2);
    }

    [Fact]
    public void ComputeQueryHash_NormalisesWhitespace()
    {
        var hash1 = AuditService.ComputeQueryHash("SELECT Id FROM Orders");
        var hash2 = AuditService.ComputeQueryHash("  select id from orders  ");
        Assert.Equal(hash1, hash2);
    }

    [Fact]
    public void ComputeQueryHash_DifferentQueries_DifferentHashes()
    {
        var hash1 = AuditService.ComputeQueryHash("SELECT Id FROM Orders");
        var hash2 = AuditService.ComputeQueryHash("SELECT Id FROM Customers");
        Assert.NotEqual(hash1, hash2);
    }

    [Fact]
    public void ComputeQueryHash_ReturnsLowercaseHex()
    {
        var hash = AuditService.ComputeQueryHash("SELECT 1");
        Assert.Matches("^[0-9a-f]{64}$", hash);
    }

    [Fact]
    public void LogInvocation_DoesNotThrow_ForNormalEntry()
    {
        var svc = BuildService();
        var entry = new MsSqlMcpServer.Models.AuditLogEntry(
            DateTimeOffset.UtcNow, "test-user", "AIAgent",
            "query_data", "abc123", "Sales", 5, false, [],
            120, false, null);

        var ex = Record.Exception(() => svc.LogInvocation(entry));
        Assert.Null(ex);
    }

    [Fact]
    public void LogInvocation_BlockedEntry_DoesNotThrow()
    {
        var svc = BuildService();
        var entry = new MsSqlMcpServer.Models.AuditLogEntry(
            DateTimeOffset.UtcNow, "attacker", "AIAgent",
            "query_data", "evil123", "Sales", 0, false, [],
            5, true, "Forbidden keyword detected.");

        var ex = Record.Exception(() => svc.LogInvocation(entry));
        Assert.Null(ex);
    }
}
