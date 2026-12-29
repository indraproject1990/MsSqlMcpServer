using Microsoft.Extensions.Options;
using MsSqlMcpServer.Services;

namespace MsSqlMcpServer.Tests.Services;

public class PiiMaskingServiceTests
{
    private static PiiMaskingService BuildService(Action<PiiFieldRegistryOptions>? configure = null)
    {
        var opts = new PiiFieldRegistryOptions
        {
            Redact = ["ssn", "taxid"],
            MaskName = ["firstname", "lastname", "fullname"],
            MaskEmail = ["email", "emailaddress"],
            MaskPhone = ["phone", "phonenumber", "mobile"],
            MaskAccount = ["accountnumber", "cardnumber"],
            MaskDob = ["dateofbirth", "dob", "birthdate"],
            RoleGated = ["salary", "compensation"],
            KeywordFallbackPatterns = ["secret", "password", "credential"]
        };
        configure?.Invoke(opts);
        return new PiiMaskingService(Options.Create(opts));
    }

    [Theory]
    [InlineData("ssn", PiiCategory.Redact)]
    [InlineData("SSN", PiiCategory.Redact)]
    [InlineData("firstname", PiiCategory.MaskName)]
    [InlineData("email", PiiCategory.MaskEmail)]
    [InlineData("phone", PiiCategory.MaskPhone)]
    [InlineData("accountnumber", PiiCategory.MaskAccount)]
    [InlineData("dob", PiiCategory.MaskDob)]
    [InlineData("salary", PiiCategory.RoleGated)]
    [InlineData("productid", PiiCategory.None)]
    public void GetCategory_ReturnsCorrectCategory(string column, PiiCategory expected)
    {
        var svc = BuildService();
        Assert.Equal(expected, svc.GetCategory(column));
    }

    [Fact]
    public void GetCategory_KeywordFallback_MatchesSecretInColumnName()
    {
        var svc = BuildService();
        Assert.NotEqual(PiiCategory.None, svc.GetCategory("ApiSecretKey"));
    }

    [Fact]
    public void IsPiiField_ReturnsFalse_ForNonPiiColumn()
    {
        var svc = BuildService();
        Assert.False(svc.IsPiiField("ProductId"));
    }

    [Fact]
    public void IsPiiField_ReturnsTrue_ForPiiColumn()
    {
        var svc = BuildService();
        Assert.True(svc.IsPiiField("email"));
    }

    [Fact]
    public void Mask_RedactsRedactCategory()
    {
        var svc = BuildService();
        var rows = new dynamic[] { new System.Dynamic.ExpandoObject() };
        ((IDictionary<string, object>)rows[0])["ssn"] = "123-45-6789";
        ((IDictionary<string, object>)rows[0])["ProductId"] = 42;

        var result = svc.Mask(rows);

        Assert.Single(result.Rows);
        Assert.Equal("[REDACTED]", result.Rows[0]["ssn"]);
        Assert.Equal(42, result.Rows[0]["ProductId"]);
        Assert.True(result.MaskingApplied);
        Assert.Contains("ssn", result.MaskedFields);
    }

    [Fact]
    public void Mask_MasksEmailCorrectly()
    {
        var svc = BuildService();
        var rows = new dynamic[] { new System.Dynamic.ExpandoObject() };
        ((IDictionary<string, object>)rows[0])["email"] = "john.doe@example.com";

        var result = svc.Mask(rows);
        var maskedEmail = result.Rows[0]["email"]?.ToString();

        Assert.NotNull(maskedEmail);
        Assert.StartsWith("j***@", maskedEmail);
    }

    [Fact]
    public void Mask_MasksNameToInitials()
    {
        var svc = BuildService();
        var rows = new dynamic[] { new System.Dynamic.ExpandoObject() };
        ((IDictionary<string, object>)rows[0])["fullname"] = "John Doe";

        var result = svc.Mask(rows);
        var maskedName = result.Rows[0]["fullname"]?.ToString();

        Assert.NotNull(maskedName);
        Assert.Contains("J.", maskedName);
        Assert.Contains("D.", maskedName);
    }

    [Fact]
    public void Mask_NoMasking_WhenNoPiiColumns()
    {
        var svc = BuildService();
        var rows = new dynamic[] { new System.Dynamic.ExpandoObject() };
        ((IDictionary<string, object>)rows[0])["ProductId"] = 1;
        ((IDictionary<string, object>)rows[0])["Name"] = "Widget";

        var result = svc.Mask(rows);
        Assert.False(result.MaskingApplied);
        Assert.Empty(result.MaskedFields);
    }

    [Fact]
    public void Mask_EmptyRowSet_ReturnsEmpty()
    {
        var svc = BuildService();
        var result = svc.Mask([]);
        Assert.Empty(result.Rows);
        Assert.False(result.MaskingApplied);
    }
}
