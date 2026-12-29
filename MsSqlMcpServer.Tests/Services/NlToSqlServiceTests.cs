using MsSqlMcpServer.Models;
using MsSqlMcpServer.Services;

namespace MsSqlMcpServer.Tests.Services;

public class NlToSqlServiceTests
{
    private static readonly IReadOnlyList<string> AllowedSchemas = ["Sales", "Purchasing"];

    [Fact]
    public void Translate_ParsesSchemaAndTableFromIntent()
    {
        var intent = new SearchIntent("find records in Sales.Orders where Status is Active", null);
        var result = NlToSqlService.Translate(intent, AllowedSchemas);

        Assert.False(result.IsAmbiguous);
        Assert.False(result.IsMutationBlocked);
        Assert.NotNull(result.Request);
        Assert.Contains("Sales", result.Request!.Sql);
        Assert.Contains("Orders", result.Request.Sql);
    }

    [Fact]
    public void Translate_ExtractsEqualityPredicate()
    {
        var intent = new SearchIntent("find records in Sales.Customers where Region is West", null);
        var result = NlToSqlService.Translate(intent, AllowedSchemas);

        Assert.NotNull(result.Request);
        Assert.Contains("WHERE", result.Request!.Sql);
        Assert.Contains("[Region]", result.Request.Sql);
        Assert.True(result.Request.Parameters.ContainsValue("West"));
    }

    [Fact]
    public void Translate_BlocksMutationIntent_Delete()
    {
        var intent = new SearchIntent("delete all records from Sales.Orders", null);
        var result = NlToSqlService.Translate(intent, AllowedSchemas);

        Assert.True(result.IsMutationBlocked);
        Assert.Null(result.Request);
    }

    [Fact]
    public void Translate_BlocksMutationIntent_Update()
    {
        var intent = new SearchIntent("update the price in Sales.Products", null);
        var result = NlToSqlService.Translate(intent, AllowedSchemas);

        Assert.True(result.IsMutationBlocked);
    }

    [Fact]
    public void Translate_ReturnsAmbiguous_WhenNoTableSpecified()
    {
        var intent = new SearchIntent("find something", null);
        var result = NlToSqlService.Translate(intent, AllowedSchemas);

        Assert.True(result.IsAmbiguous);
        Assert.NotNull(result.ClarificationMessage);
    }

    [Fact]
    public void Translate_UsesSchemaHint_WhenSingleSchemaNotDeducible()
    {
        var intent = new SearchIntent("find records in Orders where Id is 1", "Sales");
        var result = NlToSqlService.Translate(intent, AllowedSchemas);

        Assert.False(result.IsAmbiguous);
        Assert.NotNull(result.Request);
        Assert.Equal("Sales", result.Request!.SchemaName);
    }

    [Fact]
    public void Translate_GeneratedSql_StartsWithSelectTop500()
    {
        var intent = new SearchIntent("find records in Sales.Products", null);
        var result = NlToSqlService.Translate(intent, AllowedSchemas);

        Assert.NotNull(result.Request);
        Assert.StartsWith("SELECT TOP 500", result.Request!.Sql, StringComparison.OrdinalIgnoreCase);
    }
}
