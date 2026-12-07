using System.Security.Cryptography;
using System.Text;
using TablesToMeaning.Application.Usage;

namespace TablesToMeaning.Api.Endpoints;

/// <summary>The anonymous usage counts for the operator, by day.</summary>
/// <param name="Days">Days, oldest first (at most 90).</param>
public sealed record UsageDto(IReadOnlyList<UsageDay> Days);

/// <summary>
/// <c>GET /api/usage</c>: the anonymous daily counts, only with the <c>X-Usage-Token</c> header equal to the
/// <c>Usage:Token</c> setting. Without that setting the endpoint does not exist (404); the counts are still logged hourly.
/// </summary>
public static class UsageEndpoints
{
    /// <summary>The header that carries the token.</summary>
    public const string TokenHeader = "X-Usage-Token";

    /// <summary>Maps the endpoint.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The same route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapUsageEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet($"{ApiFallbackEndpoints.ApiPrefix}/usage", Usage).RequireRateLimiting(RateLimitSettings.SessionsPolicy);
        return endpoints;
    }

    private static IResult Usage(HttpContext context, IConfiguration configuration, UsageCounter counter)
    {
        if (configuration["Usage:Token"] is not { Length: > 0 } token)
        {
            return TypedResults.NotFound();
        }

        var given = context.Request.Headers[TokenHeader].FirstOrDefault() ?? string.Empty;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(token))
            ? TypedResults.Ok(new UsageDto(counter.Snapshot()))
            : TypedResults.Unauthorized();
    }
}
