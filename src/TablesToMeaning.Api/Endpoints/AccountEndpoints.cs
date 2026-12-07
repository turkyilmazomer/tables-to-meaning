using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using TablesToMeaning.Api.Accounts;
using TablesToMeaning.Application.Accounts;
using TablesToMeaning.Application.Errors;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Api.Endpoints;

/// <summary>A request for a sign-in link.</summary>
/// <param name="Email">The address.</param>
/// <param name="Locale">The UI language, for the e-mail.</param>
public sealed record LinkRequest(string? Email, string? Locale);

/// <summary>A sign-in link's token, from the page the link opens.</summary>
/// <param name="Token">The token.</param>
public sealed record VerifyRequest(string? Token);

/// <summary>A session to keep.</summary>
/// <param name="SessionId">The session.</param>
/// <param name="Name">The name to show.</param>
public sealed record SaveRequest(string? SessionId, string? Name);

/// <summary>Who is signed in.</summary>
/// <param name="Authenticated">Someone is.</param>
/// <param name="Email">Their address.</param>
/// <param name="Since">When the account was activated.</param>
/// <param name="MaxOntologies">How many ontologies an account keeps.</param>
public sealed record MeDto(bool Authenticated, string? Email, DateTimeOffset? Since, int MaxOntologies);

/// <summary>The account's ontologies.</summary>
/// <param name="Ontologies">Oldest first.</param>
/// <param name="MaxOntologies">The limit.</param>
public sealed record OntologiesDto(IReadOnlyList<OntologySummary> Ontologies, int MaxOntologies);

/// <summary>Sign-in links, the signed-in account and its ontologies.</summary>
public static class AccountEndpoints
{
    /// <summary>Maps the endpoints.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The same route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var auth = endpoints.MapGroup($"{ApiFallbackEndpoints.ApiPrefix}/auth");
        auth.MapPost("/link", LinkAsync).RequireRateLimiting(AccountSetup.AuthPolicy);
        auth.MapPost("/verify", VerifyAsync).RequireRateLimiting(AccountSetup.AuthPolicy);
        auth.MapPost("/logout", LogoutAsync);
        var account = endpoints.MapGroup($"{ApiFallbackEndpoints.ApiPrefix}/account");
        account.MapGet("/", MeAsync);
        account.MapDelete("/", DeleteAccountAsync).RequireAuthorization();
        account.MapGet("/ontologies", ListAsync).RequireAuthorization();
        account.MapPost("/ontologies", SaveAsync).RequireAuthorization();
        account.MapDelete("/ontologies/{sessionId}", DeleteOntologyAsync).RequireAuthorization();
        return endpoints;
    }

    /// <summary>The answer to a save, shared by the save endpoint and the upload.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <param name="settings">The limits.</param>
    /// <returns>The error, or null when saved.</returns>
    public static UserError? SaveError(SaveOutcome outcome, AccountSettings settings) => outcome switch
    {
        SaveOutcome.Saved => null,
        SaveOutcome.NotFound => UserError.Of("session.expired"),
        SaveOutcome.OwnedByOther => UserError.Of("account.ownedByOther"),
        SaveOutcome.QuotaReached => UserError.Of("account.quota", ("max", settings.MaxOntologies.ToString(CultureInfo.InvariantCulture))),
        _ => UserError.Of("account.storageFull"),
    };

    /// <summary>The same answer whether the address is new, known or sent too many links: nobody learns who has an account.</summary>
    private static async Task<IResult> LinkAsync(LinkRequest request, AccountService accounts, CancellationToken cancellationToken) =>
        await accounts.RequestLinkAsync(request.Email, request.Locale, cancellationToken) switch
        {
            LinkRequestOutcome.Sent or LinkRequestOutcome.TooManyForAddress => TypedResults.Accepted((string?)null, new { sent = true }),
            LinkRequestOutcome.InvalidEmail => GuidedResults.Problem(UserError.Of("account.invalidEmail"), StatusCodes.Status400BadRequest),
            LinkRequestOutcome.BudgetExhausted => GuidedResults.Problem(UserError.Of("account.emailBudget"), StatusCodes.Status503ServiceUnavailable),
            _ => GuidedResults.Problem(UserError.Of("account.sendFailed"), StatusCodes.Status503ServiceUnavailable),
        };

    private static async Task<IResult> VerifyAsync(VerifyRequest request, HttpContext context, AccountService accounts, AccountSettings settings, CancellationToken cancellationToken)
    {
        if (await accounts.VerifyAsync(request.Token, cancellationToken) is not { } account)
        {
            return GuidedResults.Problem(UserError.Of("account.linkInvalid"), StatusCodes.Status400BadRequest);
        }

        await AccountSetup.SignInAsync(context, account);
        return TypedResults.Ok(new MeDto(true, account.Email, account.ActivatedAt, settings.MaxOntologies));
    }

    private static async Task<IResult> LogoutAsync(HttpContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> MeAsync(HttpContext context, AccountService accounts, AccountSettings settings, CancellationToken cancellationToken) =>
        AccountSetup.AccountId(context.User) is { } accountId && await accounts.FindAsync(accountId, cancellationToken) is { } account
            ? TypedResults.Ok(new MeDto(true, account.Email, account.ActivatedAt, settings.MaxOntologies))
            : TypedResults.Ok(new MeDto(false, null, null, settings.MaxOntologies));

    private static async Task<IResult> DeleteAccountAsync(HttpContext context, AccountService accounts, CancellationToken cancellationToken)
    {
        await accounts.DeleteAccountAsync(AccountSetup.AccountId(context.User)!, cancellationToken);
        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> ListAsync(HttpContext context, AccountService accounts, AccountSettings settings, CancellationToken cancellationToken) =>
        TypedResults.Ok(new OntologiesDto(await accounts.ListAsync(AccountSetup.AccountId(context.User)!, cancellationToken), settings.MaxOntologies));

    private static async Task<IResult> SaveAsync(SaveRequest request, HttpContext context, AccountService accounts, AccountSettings settings, CancellationToken cancellationToken)
    {
        if (!SessionId.TryParse(request.SessionId ?? string.Empty, out var sessionId))
        {
            return GuidedResults.SessionNotFound();
        }

        var outcome = await accounts.SaveAsync(AccountSetup.AccountId(context.User)!, sessionId, request.Name ?? string.Empty, cancellationToken);
        if (SaveError(outcome, settings) is not { } error)
        {
            return TypedResults.Ok(new { saved = true });
        }

        var status = outcome == SaveOutcome.NotFound ? StatusCodes.Status404NotFound : StatusCodes.Status409Conflict;
        return GuidedResults.Problem(error, status);
    }

    private static async Task<IResult> DeleteOntologyAsync(string sessionId, HttpContext context, AccountService accounts, CancellationToken cancellationToken) =>
        SessionId.TryParse(sessionId, out var id) && await accounts.DeleteOntologyAsync(AccountSetup.AccountId(context.User)!, id, cancellationToken)
            ? TypedResults.NoContent()
            : GuidedResults.SessionNotFound();
}
