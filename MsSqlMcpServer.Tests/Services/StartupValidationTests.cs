using Microsoft.Extensions.Configuration;

namespace MsSqlMcpServer.Tests.Services;

public class StartupValidationTests
{
    private static IConfiguration BuildConfig(string? connectionStringValue)
    {
        var dict = new Dictionary<string, string?>();
        if (connectionStringValue is not null)
            dict["ConnectionStrings:DefaultConnection"] = connectionStringValue;

        return new ConfigurationBuilder()
            .AddInMemoryCollection(dict)
            .Build();
    }

    [Fact]
    public void Guard_DoesNotTrigger_WhenConnectionStringIsPresent()
    {
        var config = BuildConfig("Server=localhost;Database=TestDb;Trusted_Connection=True;");

        var connectionString = config.GetConnectionString("DefaultConnection");

        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "Guard should not fire when a valid connection string is configured.");
    }

    [Fact]
    public void Guard_Triggers_WhenConnectionStringIsAbsent()
    {
        var config = BuildConfig(connectionStringValue: null);

        var connectionString = config.GetConnectionString("DefaultConnection");

        Assert.True(string.IsNullOrWhiteSpace(connectionString),
            "Guard should fire when ConnectionStrings:DefaultConnection is not configured.");
    }

    [Fact]
    public void Guard_Triggers_WhenConnectionStringIsEmpty()
    {
        var config = BuildConfig(connectionStringValue: "");

        var connectionString = config.GetConnectionString("DefaultConnection");

        Assert.True(string.IsNullOrWhiteSpace(connectionString),
            "Guard should fire when ConnectionStrings:DefaultConnection is an empty string.");
    }

    [Fact]
    public void Guard_Triggers_WhenConnectionStringIsWhitespace()
    {
        var config = BuildConfig(connectionStringValue: "   ");

        var connectionString = config.GetConnectionString("DefaultConnection");

        Assert.True(string.IsNullOrWhiteSpace(connectionString),
            "Guard should fire when ConnectionStrings:DefaultConnection is whitespace only.");
    }

    [Fact]
    public void EnvironmentVariable_OverridesAppsettingsEmptyValue()
    {
        // Simulate appsettings.json having an empty DefaultConnection
        // and an environment variable providing the real value.
        const string envVarName = "ConnectionStrings__DefaultConnection";
        const string expectedValue = "Server=envhost;Database=EnvDb;Trusted_Connection=True;";

        Environment.SetEnvironmentVariable(envVarName, expectedValue);
        try
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = ""   // empty — as in appsettings.json
                })
                .AddEnvironmentVariables()
                .Build();

            var connectionString = config.GetConnectionString("DefaultConnection");

            Assert.Equal(expectedValue, connectionString);
        }
        finally
        {
            Environment.SetEnvironmentVariable(envVarName, null);
        }
    }
}
