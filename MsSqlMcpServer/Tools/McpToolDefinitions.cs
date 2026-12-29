using ModelContextProtocol.Server;
using MsSqlMcpServer.Models;
using MsSqlMcpServer.Services;
using System.ComponentModel;
using System.Diagnostics;

namespace MsSqlMcpServer.Tools;

[McpServerToolType]
public sealed class McpToolDefinitions
{
    private readonly MsSqlService _sqlService;
    private readonly SchemaValidationService _schemaValidation;
    private readonly QueryValidationService _queryValidation;
    private readonly PiiMaskingService _piiMasking;
    private readonly AuditService _audit;
    private readonly CallerContextService _callerContext;

    public McpToolDefinitions(
        MsSqlService sqlService,
        SchemaValidationService schemaValidation,
        QueryValidationService queryValidation,
        PiiMaskingService piiMasking,
        AuditService audit,
        CallerContextService callerContext)
    {
        _sqlService = sqlService;
        _schemaValidation = schemaValidation;
        _queryValidation = queryValidation;
        _piiMasking = piiMasking;
        _audit = audit;
        _callerContext = callerContext;
    }

    // ── helpers ─────────────────────────────────────────────────────────────

    private static string GetIdentity() =>
        // Identity comes from the MCP_CALLER_IDENTITY environment variable.
        // Set by the MCP host before invoking the server process.
        Environment.GetEnvironmentVariable("MCP_CALLER_IDENTITY") ?? "anonymous";

    private static string GetSession() =>
        Environment.GetEnvironmentVariable("MCP_SESSION_ID") ?? Guid.NewGuid().ToString();

    // ── US1: Schema Discovery ────────────────────────────────────────────────

    [McpServerTool(Name = "list_approved_schemas")]
    [Description("Returns the list of database schemas the authenticated caller is permitted to query.")]
    public object ListApprovedSchemas()
    {
        var sw = Stopwatch.StartNew();
        var caller = _callerContext.Resolve(GetIdentity(), GetSession());
        if (caller is null)
        {
            _audit.LogInvocation(BlockedEntry("list_approved_schemas", null, null, sw, "Unauthenticated"));
            return ErrorResponse("Access denied. Please verify your credentials.");
        }

        var schemas = _schemaValidation.GetAllowed(caller.Role);
        _audit.LogInvocation(new AuditLogEntry(
            DateTimeOffset.UtcNow, caller.Identity, caller.Role.ToString(),
            "list_approved_schemas", null, null, 0, false, [], sw.ElapsedMilliseconds, false, null));

        return new { schemas };
    }

    [McpServerTool(Name = "describe_schema")]
    [Description("Returns tables and columns for a specified approved schema. PII column data types are suppressed.")]
    public async Task<object> DescribeSchemaAsync(
        [Description("The name of the schema to describe.")] string schema_name)
    {
        var sw = Stopwatch.StartNew();
        var caller = _callerContext.Resolve(GetIdentity(), GetSession());
        if (caller is null)
        {
            _audit.LogInvocation(BlockedEntry("describe_schema", null, schema_name, sw, "Unauthenticated"));
            return ErrorResponse("Access denied. Please verify your credentials.");
        }

        if (!_schemaValidation.IsApproved(schema_name, caller.Role))
        {
            _audit.LogInvocation(BlockedEntry("describe_schema", caller, schema_name, sw, "Schema out of scope"));
            return ErrorResponse("Query could not be completed. Contact your administrator.");
        }

        try
        {
            var columns = (await _sqlService.GetSchemaColumnsAsync(schema_name)).ToList();
            var annotated = columns.Select(c => c with
            {
                IsPiiSuppressed = _piiMasking.IsPiiField(c.ColumnName),
                DataType = _piiMasking.IsPiiField(c.ColumnName) ? "[PII]" : c.DataType
            }).ToList();

            var tables = annotated
                .GroupBy(c => c.TableName)
                .Select(g => new
                {
                    table_name = g.Key,
                    columns = g.Select(c => new
                    {
                        column_name = c.ColumnName,
                        data_type = c.DataType,
                        is_nullable = c.IsNullable,
                        is_pii = c.IsPiiSuppressed
                    })
                });

            _audit.LogInvocation(new AuditLogEntry(
                DateTimeOffset.UtcNow, caller.Identity, caller.Role.ToString(),
                "describe_schema", null, schema_name, 0, false, [], sw.ElapsedMilliseconds, false, null));

            return new { schema_name, tables };
        }
        catch
        {
            _audit.LogInvocation(BlockedEntry("describe_schema", caller, schema_name, sw, "Unexpected error"));
            return ErrorResponse("Query could not be completed. Contact your administrator.");
        }
    }

    // ── US2: Direct Data Query ───────────────────────────────────────────────

    [McpServerTool(Name = "query_data")]
    [Description("Executes a parameterized SELECT query against an approved schema and returns masked results.")]
    public async Task<object> QueryDataAsync(
        [Description("Parameterized SELECT statement.")] string sql,
        [Description("Named parameter values matching @paramName placeholders.")] Dictionary<string, object?>? parameters,
        [Description("Target schema name (must be in approved list).")] string schema_name)
    {
        var sw = Stopwatch.StartNew();
        var caller = _callerContext.Resolve(GetIdentity(), GetSession());
        if (caller is null)
        {
            _audit.LogInvocation(BlockedEntry("query_data", null, schema_name, sw, "Unauthenticated"));
            return ErrorResponse("Access denied. Please verify your credentials.");
        }

        if (!_schemaValidation.IsApproved(schema_name, caller.Role))
        {
            _audit.LogInvocation(BlockedEntry("query_data", caller, schema_name, sw, "Schema out of scope"));
            return ErrorResponse("Query could not be completed. Contact your administrator.");
        }

        var validation = _queryValidation.Validate(sql);
        if (!validation.IsValid)
        {
            _audit.LogInvocation(BlockedEntry("query_data", caller, schema_name, sw, validation.BlockReason, AuditService.ComputeQueryHash(sql)));
            return ErrorResponse("This operation is not permitted on this server.");
        }

        try
        {
            var request = new QueryRequest(sql, parameters ?? [], schema_name);
            var rows = (await _sqlService.ExecuteQueryAsync(request)).ToList();

            // Enforce 500-row cap
            if (rows.Count > 500)
            {
                _audit.LogInvocation(BlockedEntry("query_data", caller, schema_name, sw, "Row limit exceeded", AuditService.ComputeQueryHash(sql)));
                return ErrorResponse("Result set too large. Please add filters to narrow your query.");
            }

            var masked = _piiMasking.Mask(rows);
            _audit.LogInvocation(new AuditLogEntry(
                DateTimeOffset.UtcNow, caller.Identity, caller.Role.ToString(),
                "query_data", AuditService.ComputeQueryHash(sql), schema_name,
                masked.Rows.Count, masked.MaskingApplied, masked.MaskedFields,
                sw.ElapsedMilliseconds, false, null));

            return new
            {
                rows = masked.Rows,
                row_count = masked.Rows.Count,
                masking_applied = masked.MaskingApplied,
                masked_fields = masked.MaskedFields,
                masking_note = masked.MaskingApplied
                    ? "Note: Sensitive fields in this result have been masked per data protection policy."
                    : null
            };
        }
        catch (OperationCanceledException)
        {
            _audit.LogInvocation(BlockedEntry("query_data", caller, schema_name, sw, "Timeout", AuditService.ComputeQueryHash(sql)));
            return ErrorResponse("The request took too long. Please refine your query.");
        }
        catch
        {
            _audit.LogInvocation(BlockedEntry("query_data", caller, schema_name, sw, "Unexpected error", AuditService.ComputeQueryHash(sql)));
            return ErrorResponse("Query could not be completed. Contact your administrator.");
        }
    }

    // ── US3: Natural Language Search ─────────────────────────────────────────

    [McpServerTool(Name = "search_records")]
    [Description("Finds records using a plain-English description. Translates intent to a parameterized SELECT internally.")]
    public async Task<object> SearchRecordsAsync(
        [Description("Plain-English description of the records to find.")] string intent,
        [Description("Optional schema name to narrow resolution.")] string? schema_hint = null)
    {
        var sw = Stopwatch.StartNew();
        var caller = _callerContext.Resolve(GetIdentity(), GetSession());
        if (caller is null)
        {
            _audit.LogInvocation(BlockedEntry("search_records", null, schema_hint, sw, "Unauthenticated"));
            return ErrorResponse("Access denied. Please verify your credentials.");
        }

        var searchIntent = new SearchIntent(intent, schema_hint);
        var translation = NlToSqlService.Translate(searchIntent, _schemaValidation.GetAllowed(caller.Role));

        if (translation.IsAmbiguous)
        {
            _audit.LogInvocation(new AuditLogEntry(
                DateTimeOffset.UtcNow, caller.Identity, caller.Role.ToString(),
                "search_records", null, schema_hint, 0, false, [], sw.ElapsedMilliseconds, false, null));
            return new { clarification_needed = translation.ClarificationMessage };
        }

        if (translation.IsMutationBlocked)
        {
            _audit.LogInvocation(BlockedEntry("search_records", caller, schema_hint, sw, "Mutation intent detected"));
            return ErrorResponse("This operation is not permitted on this server.");
        }

        // Delegate to query_data pipeline
        return await QueryDataAsync(
            translation.Request!.Sql,
            translation.Request.Parameters,
            translation.Request.SchemaName);
    }

    // ── US4: Table Summary ───────────────────────────────────────────────────

    [McpServerTool(Name = "summarize_table")]
    [Description("Returns aggregate statistics for a table. No individual rows are returned. PII columns are suppressed.")]
    public async Task<object> SummarizeTableAsync(
        [Description("Schema containing the target table.")] string schema_name,
        [Description("Table to summarize.")] string table_name)
    {
        var sw = Stopwatch.StartNew();
        var caller = _callerContext.Resolve(GetIdentity(), GetSession());
        if (caller is null)
        {
            _audit.LogInvocation(BlockedEntry("summarize_table", null, schema_name, sw, "Unauthenticated"));
            return ErrorResponse("Access denied. Please verify your credentials.");
        }

        if (!_schemaValidation.IsApproved(schema_name, caller.Role))
        {
            _audit.LogInvocation(BlockedEntry("summarize_table", caller, schema_name, sw, "Schema out of scope"));
            return ErrorResponse("Query could not be completed. Contact your administrator.");
        }

        try
        {
            if (!await _sqlService.TableExistsAsync(schema_name, table_name))
            {
                _audit.LogInvocation(BlockedEntry("summarize_table", caller, schema_name, sw, "Table not found"));
                return ErrorResponse("Query could not be completed. Contact your administrator.");
            }

            var summary = await _sqlService.GetSummaryAsync(schema_name, table_name);

            // Suppress PII column statistics
            var stats = summary.ColumnStats.Select(s =>
            {
                if (_piiMasking.IsPiiField(s.ColumnName))
                    return new ColumnStat(s.ColumnName, true, null, null, null, null);
                return s;
            }).ToList();

            var result = new SummaryResult(schema_name, table_name, summary.TotalRowCount, stats);

            _audit.LogInvocation(new AuditLogEntry(
                DateTimeOffset.UtcNow, caller.Identity, caller.Role.ToString(),
                "summarize_table", null, schema_name, 0, false, [], sw.ElapsedMilliseconds, false, null));

            return result;
        }
        catch
        {
            _audit.LogInvocation(BlockedEntry("summarize_table", caller, schema_name, sw, "Unexpected error"));
            return ErrorResponse("Query could not be completed. Contact your administrator.");
        }
    }

    // ── US5: Query Plan ──────────────────────────────────────────────────────

    [McpServerTool(Name = "explain_query")]
    [Description("Returns the SQL Server estimated execution plan for a SELECT query. No data rows are returned.")]
    public async Task<object> ExplainQueryAsync(
        [Description("Parameterized SELECT statement to explain.")] string sql,
        [Description("Named parameter values.")] Dictionary<string, object?>? parameters,
        [Description("Target schema name (must be in approved list).")] string schema_name)
    {
        var sw = Stopwatch.StartNew();
        var caller = _callerContext.Resolve(GetIdentity(), GetSession());
        if (caller is null)
        {
            _audit.LogInvocation(BlockedEntry("explain_query", null, schema_name, sw, "Unauthenticated"));
            return ErrorResponse("Access denied. Please verify your credentials.");
        }

        if (!_schemaValidation.IsApproved(schema_name, caller.Role))
        {
            _audit.LogInvocation(BlockedEntry("explain_query", caller, schema_name, sw, "Schema out of scope"));
            return ErrorResponse("Query could not be completed. Contact your administrator.");
        }

        var validation = _queryValidation.Validate(sql);
        if (!validation.IsValid)
        {
            _audit.LogInvocation(BlockedEntry("explain_query", caller, schema_name, sw, validation.BlockReason, AuditService.ComputeQueryHash(sql)));
            return ErrorResponse("This operation is not permitted on this server.");
        }

        try
        {
            var request = new QueryRequest(sql, parameters ?? [], schema_name);
            var plan = await _sqlService.GetQueryPlanAsync(request);

            _audit.LogInvocation(new AuditLogEntry(
                DateTimeOffset.UtcNow, caller.Identity, caller.Role.ToString(),
                "explain_query", AuditService.ComputeQueryHash(sql), schema_name,
                0, false, [], sw.ElapsedMilliseconds, false, null));

            return new
            {
                estimated_total_cost = plan.EstimatedTotalCost,
                steps = plan.Steps.Select(s => new
                {
                    operator_name = s.Operator,
                    estimated_rows = s.EstimatedRows,
                    index_used = s.IndexUsed,
                    warning = s.Warning
                })
            };
        }
        catch
        {
            _audit.LogInvocation(BlockedEntry("explain_query", caller, schema_name, sw, "Unexpected error", AuditService.ComputeQueryHash(sql)));
            return ErrorResponse("Query could not be completed. Contact your administrator.");
        }
    }

    // ── private helpers ──────────────────────────────────────────────────────

    private static object ErrorResponse(string message) => new { error = message };

    private static AuditLogEntry BlockedEntry(
        string toolName, CallerContext? caller, string? schema,
        Stopwatch sw, string? reason, string? queryHash = null) =>
        new(DateTimeOffset.UtcNow,
            caller?.Identity ?? "unknown",
            caller?.Role.ToString() ?? "unknown",
            toolName, queryHash, schema, 0, false, [],
            sw.ElapsedMilliseconds, true, reason);
}
