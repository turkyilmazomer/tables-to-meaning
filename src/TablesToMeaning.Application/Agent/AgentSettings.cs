namespace TablesToMeaning.Application.Agent;

/// <summary>
/// Settings of the MCP tools (section <c>Mcp</c>). Limits apply per MCP session (the <c>Mcp-Session-Id</c> header, when
/// the client's protocol revision has one) and per context; global ceilings protect the server; the per-address limit is
/// only a high safety net, because every claude.ai connector reaches the server from the same few addresses.
/// </summary>
public sealed class AgentSettings
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Mcp";

    /// <summary>Gets or sets a value indicating whether the MCP endpoint is on.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Gets or sets origins a browser-based client may call from; requests without an Origin header are accepted.</summary>
    public IReadOnlyList<string> AllowedOrigins { get; set; } = ["https://claude.ai", "https://claude.com"];

    /// <summary>Gets or sets how long a context lives after it was opened.</summary>
    public TimeSpan ContextLifetime { get; set; } = TimeSpan.FromHours(24);

    /// <summary>Gets or sets the most contexts open at once (server-wide); opening one more is refused until one expires.</summary>
    public int MaxContexts { get; set; } = 500;

    /// <summary>Gets or sets tool calls per MCP session per minute.</summary>
    public int CallsPerSessionPerMinute { get; set; } = 120;

    /// <summary>Gets or sets contexts opened per MCP session per minute.</summary>
    public int OpensPerSessionPerMinute { get; set; } = 10;

    /// <summary>Gets or sets queries per MCP session per minute.</summary>
    public int QueriesPerSessionPerMinute { get; set; } = 30;

    /// <summary>Gets or sets tool calls per context per minute.</summary>
    public int CallsPerContextPerMinute { get; set; } = 60;

    /// <summary>Gets or sets queries per context per minute.</summary>
    public int QueriesPerContextPerMinute { get; set; } = 15;

    /// <summary>Gets or sets the build tool calls (read a step, decide, check a metric, complete a step) per context per minute.</summary>
    public int BuildsPerContextPerMinute { get; set; } = 150;

    /// <summary>Gets or sets contexts opened per minute, server-wide.</summary>
    public int GlobalOpensPerMinute { get; set; } = 120;

    /// <summary>Gets or sets queries per minute, server-wide.</summary>
    public int GlobalQueriesPerMinute { get; set; } = 600;

    /// <summary>Gets or sets requests to the MCP endpoint per client address per minute (a high safety net only).</summary>
    public int RequestsPerAddressPerMinute { get; set; } = 3000;

    /// <summary>Gets or sets the most rows a query returns to the agent (the app keeps up to the guard's limit).</summary>
    public int MaxRows { get; set; } = 50;

    /// <summary>Gets or sets the most characters of one value returned to the agent.</summary>
    public int MaxCellLength { get; set; } = 200;

    /// <summary>Gets or sets the longest question.</summary>
    public int MaxQuestionLength { get; set; } = 300;

    /// <summary>Gets or sets the longest query.</summary>
    public int MaxSqlLength { get; set; } = 4000;

    /// <summary>Gets or sets the most targets of one path request.</summary>
    public int MaxPathTargets { get; set; } = 5;

    /// <summary>Gets or sets the most values returned for a list or an attribute.</summary>
    public int MaxValues { get; set; } = 20;

    /// <summary>Gets or sets the most concepts a query may name.</summary>
    public int MaxConcepts { get; set; } = 20;

    /// <summary>Gets or sets the public address of the app, for watch links (empty: relative links).</summary>
    public string PublicBaseUrl { get; set; } = string.Empty;
}
