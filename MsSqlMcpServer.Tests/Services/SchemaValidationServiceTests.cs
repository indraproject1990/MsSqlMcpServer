using Microsoft.Extensions.Configuration;
using MsSqlMcpServer.Models;
using MsSqlMcpServer.Services;

namespace MsSqlMcpServer.Tests.Services;

public class SchemaValidationServiceTests
{
    private static SchemaValidationService BuildService(Dictionary<string, string?> config)
    {
        var cfg = new ConfigurationBuilder()
            .AddInMemoryCollection(config)
            .Build();
        return new SchemaValidationService(cfg);
    }

    [Fact]
    public void IsApproved_ReturnsFalse_WhenSchemaNotInList()
    {
        var svc = BuildService(new()
        {
            ["AllowedSchemas:AIAgent:0"] = "Sales"
        });

        Assert.False(svc.IsApproved("HumanResources", CallerRole.AIAgent));
    }

    [Fact]
    public void IsApproved_ReturnsTrue_WhenSchemaInList()
    {
        var svc = BuildService(new()
        {
            ["AllowedSchemas:AIAgent:0"] = "Sales"
        });

        Assert.True(svc.IsApproved("Sales", CallerRole.AIAgent));
    }

    [Fact]
    public void IsApproved_IsCaseInsensitive()
    {
        var svc = BuildService(new()
        {
            ["AllowedSchemas:AIAgent:0"] = "Sales"
        });

        Assert.True(svc.IsApproved("SALES", CallerRole.AIAgent));
        Assert.True(svc.IsApproved("sales", CallerRole.AIAgent));
    }

    [Fact]
    public void IsApproved_DBAAdmin_WildcardGrantsAll()
    {
        var svc = BuildService(new()
        {
            ["AllowedSchemas:DBAAdmin:0"] = "*"
        });

        Assert.True(svc.IsApproved("AnySchema", CallerRole.DBAAdmin));
        Assert.True(svc.IsApproved("HumanResources", CallerRole.DBAAdmin));
    }

    [Fact]
    public void GetAllowed_ReturnsCorrectSchemas_ForRole()
    {
        var svc = BuildService(new()
        {
            ["AllowedSchemas:Developer:0"] = "Sales",
            ["AllowedSchemas:Developer:1"] = "Purchasing"
        });

        var allowed = svc.GetAllowed(CallerRole.Developer);
        Assert.Equal(2, allowed.Count);
        Assert.Contains("Sales", allowed);
        Assert.Contains("Purchasing", allowed);
    }

    [Fact]
    public void GetAllowed_EmptyList_WhenRoleHasNoConfig()
    {
        var svc = BuildService(new());
        var allowed = svc.GetAllowed(CallerRole.QAAnalyst);
        Assert.Empty(allowed);
    }
}
