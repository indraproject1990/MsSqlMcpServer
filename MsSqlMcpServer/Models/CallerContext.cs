namespace MsSqlMcpServer.Models;

public enum CallerRole
{
    AIAgent,
    Developer,
    QAAnalyst,
    DBAAdmin
}

public sealed record CallerContext(
    string Identity,
    CallerRole Role,
    string SessionId);
