using TablesToMeaning.Api.Mcp;
using HealthEndpoints = TablesToMeaning.ServiceDefaults.Extensions;

namespace TablesToMeaning.Api;

/// <summary>Moves visitors of secondary addresses to the main one (section <c>HostRedirect</c>).</summary>
public sealed class HostRedirectSettings
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "HostRedirect";

    /// <summary>Gets or sets the main address, such as <c>https://ontology.example.com</c>. Empty turns the redirect off.</summary>
    public string TargetUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets the host names that move to <see cref="TargetUrl"/>, such as the address a host generated.</summary>
    public IReadOnlyList<string> FromHosts { get; set; } = [];
}

/// <summary>
/// A permanent redirect (301) from a secondary host name to the main address, with the path and query kept. Only reads
/// (GET and HEAD) move. The MCP endpoint and the health checks never do: an assistant set up with the old address keeps
/// working, and the hosting platform's health checks are answered where they arrive.
/// </summary>
public static class HostRedirect
{
    /// <summary>Uses the redirect when <c>HostRedirect:TargetUrl</c> and at least one <c>HostRedirect:FromHosts</c> are set.</summary>
    /// <param name="app">The application.</param>
    public static void UseHostRedirect(this WebApplication app)
    {
        var settings = app.Configuration.GetSection(HostRedirectSettings.SectionName).Get<HostRedirectSettings>() ?? new HostRedirectSettings();
        if (!Uri.TryCreate(settings.TargetUrl, UriKind.Absolute, out var target) || target.Scheme is not ("https" or "http"))
        {
            return;
        }

        // The main host itself never redirects, so a mistaken setting cannot make a loop.
        var fromHosts = settings.FromHosts
            .Where(host => !string.Equals(host, target.Host, StringComparison.OrdinalIgnoreCase))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (fromHosts.Count == 0)
        {
            return;
        }

        var origin = target.GetLeftPart(UriPartial.Authority);
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            if (Moves(request, fromHosts))
            {
                context.Response.StatusCode = StatusCodes.Status301MovedPermanently;
                context.Response.Headers.Location = $"{origin}{request.PathBase}{request.Path}{request.QueryString}";
                return;
            }

            await next(context);
        });
    }

    private static bool Moves(HttpRequest request, HashSet<string> fromHosts) =>
        (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        && fromHosts.Contains(request.Host.Host)
        && !request.Path.StartsWithSegments(McpSetup.Path, StringComparison.OrdinalIgnoreCase)
        && !request.Path.StartsWithSegments(HealthEndpoints.HealthEndpointPath, StringComparison.OrdinalIgnoreCase)
        && !request.Path.StartsWithSegments(HealthEndpoints.AlivenessEndpointPath, StringComparison.OrdinalIgnoreCase);
}
