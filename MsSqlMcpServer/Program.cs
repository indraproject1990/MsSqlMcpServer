using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using MsSqlMcpServer.Services;
using MsSqlMcpServer.Tools;

var builder = Host.CreateApplicationBuilder(args);

builder.Configuration
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
    .AddEnvironmentVariables();

builder.Services.Configure<QueryLimitsOptions>(
    builder.Configuration.GetSection("QueryLimits"));
builder.Services.Configure<PiiFieldRegistryOptions>(
    builder.Configuration.GetSection("PiiFieldRegistry"));

builder.Services.AddScoped<MsSqlService>();
builder.Services.AddScoped<SchemaValidationService>();
builder.Services.AddScoped<QueryValidationService>();
builder.Services.AddScoped<PiiMaskingService>();
builder.Services.AddSingleton<AuditService>();
builder.Services.AddScoped<CallerContextService>();

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithTools<McpToolDefinitions>();

var app = builder.Build();

var connectionString = app.Services.GetRequiredService<IConfiguration>()
    .GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    await Console.Error.WriteLineAsync(
        "FATAL: Connection string is not configured. " +
        "Set the 'ConnectionStrings__DefaultConnection' environment variable.");
    Environment.Exit(1);
}

var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
var logger = app.Services.GetRequiredService<Microsoft.Extensions.Logging.ILogger<Program>>();
lifetime.ApplicationStarted.Register(() =>
    logger.LogInformation("MCP Server Constitution v1.0.0 loaded"));

await app.RunAsync();

