using Microsoft.Extensions.Options;
using MsSqlMcpServer.Services;

namespace MsSqlMcpServer.Tests.Services;

public class QueryValidationServiceTests
{
    private static QueryValidationService BuildService(int maxJoins = 5)
    {
        var opts = Options.Create(new QueryLimitsOptions { MaxJoins = maxJoins });
        var pii = new PiiMaskingService(Options.Create(new PiiFieldRegistryOptions()));
        return new QueryValidationService(opts, pii);
    }

    [Fact]
    public void Validate_AcceptsValidSelectQuery()
    {
        var svc = BuildService();
        var result = svc.Validate("SELECT Id, Name FROM [Sales].[Orders]");
        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("INSERT INTO Orders VALUES (1)")]
    [InlineData("UPDATE Orders SET Status = 1")]
    [InlineData("DELETE FROM Orders")]
    [InlineData("DROP TABLE Orders")]
    [InlineData("ALTER TABLE Orders ADD Column1 INT")]
    [InlineData("TRUNCATE TABLE Orders")]
    [InlineData("EXEC sp_help")]
    [InlineData("EXECUTE dbo.StoredProc")]
    public void Validate_BlocksForbiddenKeywords(string sql)
    {
        var svc = BuildService();
        var result = svc.Validate(sql);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void Validate_BlocksSelectStar()
    {
        var svc = BuildService();
        var result = svc.Validate("SELECT * FROM [Sales].[Orders]");
        Assert.False(result.IsValid);
    }

    [Fact]
    public void Validate_BlocksTooManyJoins()
    {
        var svc = BuildService(maxJoins: 2);
        var sql = "SELECT a.Id FROM A a JOIN B b ON a.Id = b.Id JOIN C c ON b.Id = c.Id JOIN D d ON c.Id = d.Id";
        var result = svc.Validate(sql);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void Validate_AllowsMaxJoinsExactly()
    {
        var svc = BuildService(maxJoins: 2);
        var sql = "SELECT a.Id FROM A a JOIN B b ON a.Id = b.Id JOIN C c ON b.Id = c.Id";
        var result = svc.Validate(sql);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_BlocksEmptyQuery()
    {
        var svc = BuildService();
        var result = svc.Validate("   ");
        Assert.False(result.IsValid);
    }

    [Fact]
    public void Validate_BlocksNonSelectQuery()
    {
        var svc = BuildService();
        var result = svc.Validate("MERGE INTO Orders USING ...");
        Assert.False(result.IsValid);
    }
}
