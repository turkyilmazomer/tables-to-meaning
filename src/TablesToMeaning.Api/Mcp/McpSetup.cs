using System.Reflection;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Protocol;
using TablesToMeaning.Application.Agent;

namespace TablesToMeaning.Api.Mcp;

/// <summary>
/// The MCP endpoint (<c>/mcp</c>, Streamable HTTP): the tools, an Origin check and a per-address safety net. The real
/// limits (per MCP session, per context, server-wide) are in <see cref="AgentRateLimiter"/>.
/// </summary>
public static class McpSetup
{
    /// <summary>The path of the endpoint.</summary>
    public const string Path = "/mcp";

    /// <summary>The MCP session header.</summary>
    public const string SessionHeader = "Mcp-Session-Id";

    /// <summary>The rate limiter policy of the per-address safety net.</summary>
    public const string SafetyNetPolicy = "mcp";

    private const string UnknownClient = "unknown";

    /// <summary>Adds the settings, the MCP server with its tools and the safety net policy.</summary>
    /// <param name="builder">The application builder.</param>
    public static void AddAgentMcp(this WebApplicationBuilder builder)
    {
        var settings = builder.Configuration.GetSection(AgentSettings.SectionName).Get<AgentSettings>() ?? new AgentSettings();
        builder.Services.AddSingleton(settings);
        builder.Services.AddHttpContextAccessor();
        builder.Services.Configure<RateLimiterOptions>(options =>
            options.AddPolicy(SafetyNetPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? UnknownClient,
                _ => new FixedWindowRateLimiterOptions { PermitLimit = settings.RequestsPerAddressPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })));
        builder.Services
            .AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation
                {
                    Name = "tables-to-meaning",
                    Title = "Tables to Meaning",
                    Version = typeof(McpSetup).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "1.0.0",
                };
                options.ServerInstructions = AgentTools.Instructions;
            })
            .WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.StatefulForInitializeClients)
            .WithTools<AgentTools>();
    }

    /// <summary>Maps the endpoint with the Origin check and the safety net, when the tools are on.</summary>
    /// <param name="app">The application.</param>
    public static void MapAgentMcp(this WebApplication app)
    {
        var settings = app.Services.GetRequiredService<AgentSettings>();
        if (!settings.Enabled)
        {
            return;
        }

        app.UseWhen(context => context.Request.Path.StartsWithSegments(Path), branch => branch.Use(async (context, next) =>
        {
            if (!OriginAllowed(context.Request.Headers.Origin.FirstOrDefault(), settings.AllowedOrigins))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { title = "This origin may not call the MCP endpoint.", status = StatusCodes.Status403Forbidden, code = "agent.origin" });
                return;
            }

            await next(context);
        }));
        app.MapMcp(Path).RequireRateLimiting(SafetyNetPolicy);
    }

    /// <summary>
    /// No Origin header (server-to-server calls, such as claude.ai connectors, and desktop clients) is accepted; a
    /// browser's Origin must be in the allow list, so a web page cannot drive the tools from a visitor's browser.
    /// </summary>
    /// <param name="origin">The Origin header.</param>
    /// <param name="allowed">The allow list.</param>
    /// <returns>Whether the request may go on.</returns>
    public static bool OriginAllowed(string? origin, IReadOnlyList<string> allowed) =>
        string.IsNullOrEmpty(origin) || allowed.Any(entry => string.Equals(entry.TrimEnd('/'), origin.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
}
