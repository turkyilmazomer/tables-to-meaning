using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using TablesToMeaning.Application.Errors;

namespace TablesToMeaning.Api;

/// <summary>Rate limits per client address (section <c>RateLimits</c>).</summary>
public sealed class RateLimitSettings
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "RateLimits";

    /// <summary>Policy for creating sessions (samples and uploads).</summary>
    public const string SessionsPolicy = "sessions";

    /// <summary>Policy for questions and Break it runs.</summary>
    public const string QueriesPolicy = "queries";

    /// <summary>Default sessions per client address per minute.</summary>
    public const int DefaultSessionsPerMinute = 5;

    /// <summary>Default questions and Break it runs per client address per minute.</summary>
    public const int DefaultQueriesPerMinute = 20;

    /// <summary>Gets or sets the sessions per client address per minute.</summary>
    public int SessionsPerMinute { get; set; } = DefaultSessionsPerMinute;

    /// <summary>Gets or sets the questions and Break it runs per client address per minute.</summary>
    public int QueriesPerMinute { get; set; } = DefaultQueriesPerMinute;
}

/// <summary>
/// Hardening of the HTTP pipeline: forwarded headers trusted only from known proxies (or from any proxy where the app
/// is reachable only through one, such as Railway), rate limits per client address, and security headers.
/// </summary>
public static class Security
{
    private const string UnknownClient = "unknown";

    /// <summary>
    /// The page may load only its own scripts, styles, images and API; it may not be framed. The one inline style allowed
    /// is the fixed stylesheet Cytoscape adds for its container (by hash; it changes only with a Cytoscape upgrade, and a
    /// test checks it).
    /// </summary>
    private const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'sha256-pgvDUBa4IjFA2yuSJ2cqcyxmNYJMborsd0ORcRv9vw8='; img-src 'self' data:; connect-src 'self'; font-src 'self'; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

    /// <summary>Adds the forwarded headers settings and the rate limiter.</summary>
    /// <param name="builder">The application builder.</param>
    public static void AddSecurity(this WebApplicationBuilder builder)
    {
        builder.Services.Configure<ForwardedHeadersOptions>(options => ConfigureForwardedHeaders(options, builder.Configuration));
        var limits = builder.Configuration.GetSection(RateLimitSettings.SectionName).Get<RateLimitSettings>() ?? new RateLimitSettings();
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.Headers.RetryAfter = TimeSpan.FromMinutes(1).TotalSeconds.ToString(CultureInfo.InvariantCulture);
                await context.HttpContext.Response.WriteAsJsonAsync(
                    new { title = UserErrors.Text("limit.rate", new Dictionary<string, string>(StringComparer.Ordinal)), status = StatusCodes.Status429TooManyRequests, code = "limit.rate", parameters = new Dictionary<string, string>(StringComparer.Ordinal) },
                    cancellationToken);
            };
            options.AddPolicy(RateLimitSettings.SessionsPolicy, context => PerClient(context, limits.SessionsPerMinute));
            options.AddPolicy(RateLimitSettings.QueriesPolicy, context => PerClient(context, limits.QueriesPerMinute));
        });
    }

    /// <summary>Uses forwarded headers, the rate limiter and the security headers.</summary>
    /// <param name="app">The application.</param>
    public static void UseSecurity(this WebApplication app)
    {
        app.UseForwardedHeaders();
        app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
            await next(context);
        });
        app.UseRateLimiter();
    }

    /// <summary>
    /// Forwarded headers come only from trusted proxies. <c>ForwardedHeaders:TrustAllProxies</c> trusts the proxy in front
    /// whatever its address (for hosts where the app is reachable only through their proxy); <c>ForwardLimit = 1</c> then
    /// takes the address that proxy appended, the rightmost one, so a client cannot choose its own address.
    /// <c>ForwardedHeaders:ForHeaderName</c> names the header that carries the address, for proxies that set their own
    /// (Railway documents <c>X-Real-IP</c>); it must be one the proxy always overwrites or appends to.
    /// </summary>
    internal static void ConfigureForwardedHeaders(ForwardedHeadersOptions options, IConfiguration configuration)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        if (configuration["ForwardedHeaders:ForHeaderName"] is { Length: > 0 } headerName)
        {
            options.ForwardedForHeaderName = headerName;
        }

        if (configuration.GetValue("ForwardedHeaders:TrustAllProxies", defaultValue: false))
        {
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            return;
        }

        foreach (var network in configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [])
        {
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        }

        foreach (var proxy in configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
        {
            options.KnownProxies.Add(System.Net.IPAddress.Parse(proxy));
        }
    }

    private static RateLimitPartition<string> PerClient(HttpContext context, int permitsPerMinute) =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? UnknownClient,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permitsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
}
