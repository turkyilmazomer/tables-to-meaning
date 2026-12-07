using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using TablesToMeaning.Api.Endpoints;
using TablesToMeaning.Application.Accounts;
using TablesToMeaning.Application.Errors;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Infrastructure.Accounts;
using TablesToMeaning.Infrastructure.Email;

namespace TablesToMeaning.Api.Accounts;

/// <summary>
/// Sign-in with a cookie: HttpOnly, SameSite=Lax, 30 days sliding, keys kept with the saved data so a deploy does not
/// sign everyone out. API calls get 401/403 instead of redirects. A session an account keeps answers only that account.
/// </summary>
public static class AccountSetup
{
    /// <summary>The cookie's name.</summary>
    public const string CookieName = "ttm.auth";

    /// <summary>The rate limiter policy of link requests and link use.</summary>
    public const string AuthPolicy = "auth";

    private const int DefaultAuthRequestsPerMinute = 5;

    /// <summary>Adds the settings, data protection, cookie authentication and the auth rate limit.</summary>
    /// <param name="builder">The application builder.</param>
    public static void AddAccounts(this WebApplicationBuilder builder)
    {
        var settings = builder.Configuration.GetSection(AccountSettings.SectionName).Get<AccountSettings>() ?? new AccountSettings();
        if (builder.Configuration["Admin:NotifyEmail"] is { Length: > 0 } notify)
        {
            settings.AdminNotifyEmail = notify;
        }

        if (builder.Configuration["App:PublicUrl"] is { Length: > 0 } publicUrl)
        {
            settings.PublicUrl = publicUrl;
        }

        builder.Services.AddSingleton(settings);
        builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection(EmailOptions.SectionName));
        builder.Services.AddDataProtection()
            .SetApplicationName("tables-to-meaning")
            .PersistKeysToFileSystem(new DirectoryInfo(KeysFolder(builder.Configuration)));
        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = CookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                options.ExpireTimeSpan = settings.SignInLifetime;
                options.SlidingExpiration = true;
                options.Events.OnRedirectToLogin = context => Status(context.Response, StatusCodes.Status401Unauthorized);
                options.Events.OnRedirectToAccessDenied = context => Status(context.Response, StatusCodes.Status403Forbidden);
                options.Events.OnValidatePrincipal = ValidateAsync;
            });
        builder.Services.AddAuthorization();
        var authPerMinute = builder.Configuration.GetValue("RateLimits:AuthPerMinute", DefaultAuthRequestsPerMinute);
        builder.Services.Configure<Microsoft.AspNetCore.RateLimiting.RateLimiterOptions>(options =>
            options.AddPolicy(AuthPolicy, context => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = authPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })));
    }

    /// <summary>Uses authentication and the ownership check of saved sessions.</summary>
    /// <param name="app">The application.</param>
    public static void UseAccounts(this WebApplication app)
    {
        app.UseAuthentication();
        app.UseAuthorization();
        app.Use(async (context, next) =>
        {
            if (SessionOf(context.Request.Path) is { } sessionId
                && await context.RequestServices.GetRequiredService<AccountService>().OwnerOfAsync(sessionId, context.RequestAborted) is { } owner
                && owner != AccountId(context.User))
            {
                // A kept session is not found for anyone but its owner (the same answer as an expired one).
                await GuidedResults.Problem(UserError.Of("session.expired"), StatusCodes.Status404NotFound).ExecuteAsync(context);
                return;
            }

            await next(context);
        });
    }

    /// <summary>The account id of a signed-in user.</summary>
    /// <param name="user">The user.</param>
    /// <returns>The id, or null.</returns>
    public static string? AccountId(ClaimsPrincipal user) => user.Identity?.IsAuthenticated == true ? user.FindFirstValue(ClaimTypes.NameIdentifier) : null;

    /// <summary>Signs an account in.</summary>
    /// <param name="context">The request.</param>
    /// <param name="account">The account.</param>
    /// <returns>A task.</returns>
    public static Task SignInAsync(HttpContext context, Account account) =>
        context.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, account.Id), new Claim(ClaimTypes.Email, account.Email)], CookieAuthenticationDefaults.AuthenticationScheme)),
            new AuthenticationProperties { IsPersistent = true });

    /// <summary>The session of an <c>/api/sessions/{id}/…</c> path, if any.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The session, or null.</returns>
    public static SessionId? SessionOf(PathString path)
    {
        var segments = (path.Value ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments is ["api", "sessions", var id, ..] && SessionId.TryParse(id, out var sessionId) ? sessionId : null;
    }

    /// <summary>The cookie keys live with the saved data (<c>Data:Root</c>, else the sessions folder), like <see cref="DataPaths"/>.</summary>
    private static string KeysFolder(ConfigurationManager configuration) => Path.Combine(
        configuration["Data:Root"] is { Length: > 0 } root
            ? Path.GetFullPath(root)
            : new Infrastructure.Sessions.SessionStorageOptions { Root = configuration["Sessions:Root"] ?? string.Empty }.ResolveRoot(),
        "keys");

    private static Task Status(HttpResponse response, int status)
    {
        response.StatusCode = status;
        return Task.CompletedTask;
    }

    /// <summary>A deleted account's cookie stops working at once.</summary>
    private static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        if (AccountId(context.Principal!) is not { } accountId
            || await context.HttpContext.RequestServices.GetRequiredService<AccountService>().FindAsync(accountId, context.HttpContext.RequestAborted) is null)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }
}
