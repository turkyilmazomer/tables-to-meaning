using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Accounts;

/// <summary>Where the account service finds its collaborators.</summary>
/// <param name="Store">Accounts, links and saved ontologies.</param>
/// <param name="Email">The e-mail sender.</param>
/// <param name="Sessions">The sessions.</param>
/// <param name="Capacity">How full the data disk is.</param>
public sealed record AccountPorts(IAccountStore Store, IEmailSender Email, ISessionStore Sessions, IStorageCapacity Capacity);

/// <summary>
/// Accounts without passwords: a sign-in link goes to the address, and using it activates the account (the first time)
/// and signs in. Links are random, stored only as a hash, work once and expire. Accounts keep up to
/// <see cref="AccountSettings.MaxOntologies"/> sessions, which the 24-hour cleanup then leaves alone.
/// </summary>
public sealed partial class AccountService(AccountSettings settings, AccountPorts ports, TimeProvider time, ILogger<AccountService> logger)
{
    private const int TokenBytes = 32;
    private const int IdBytes = 16;
    private const int MaxTokenLength = 100;
    private const int MaxNameLength = 120;
    private static readonly int StepCount = Enum.GetValues<GuidedStepKind>().Length;

    private readonly IAccountStore _store = ports.Store;

    /// <summary>Sends a sign-in link: an activation link to a new or not yet activated address, a sign-in link otherwise.</summary>
    /// <param name="email">What the user typed.</param>
    /// <param name="locale">The UI language, for the e-mail.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<LinkRequestOutcome> RequestLinkAsync(string? email, string? locale, CancellationToken cancellationToken)
    {
        if (EmailAddresses.Normalize(email) is not { } address)
        {
            return LinkRequestOutcome.InvalidEmail;
        }

        var now = time.GetUtcNow();
        var account = await _store.FindByEmailAsync(address, cancellationToken);
        if (account is null)
        {
            account = new Account(NewId(), address, now, null, null);
            await _store.SaveAccountAsync(account, cancellationToken);
        }

        if (await _store.CountLinksSinceAsync(account.Id, now.AddHours(-1), cancellationToken) >= settings.LinksPerAddressPerHour)
        {
            return LinkRequestOutcome.TooManyForAddress;
        }

        if (!await _store.TryCountEmailAsync(Day(now), settings.DailyEmailBudget, cancellationToken))
        {
            return LinkRequestOutcome.BudgetExhausted;
        }

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(TokenBytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        await _store.AddLinkAsync(new SignInLink(Hash(token), account.Id, now + settings.LinkLifetime, null), cancellationToken);

        // The token travels in the fragment: browsers never send it to a server or in a Referer header.
        var link = $"{settings.PublicUrl.TrimEnd('/')}/auth/verify#token={token}";
        var message = AccountEmails.SignIn(address, link, account.ActivatedAt is null, locale, (int)settings.LinkLifetime.TotalMinutes);
        return await ports.Email.SendAsync(message, cancellationToken) ? LinkRequestOutcome.Sent : LinkRequestOutcome.SendFailed;
    }

    /// <summary>Uses a sign-in link: activates the account the first time (and tells the operator), records the sign-in.</summary>
    /// <param name="token">The token from the link.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The signed-in account, or null for an unknown, used or expired link.</returns>
    public async Task<Account?> VerifyAsync(string? token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > MaxTokenLength)
        {
            return null;
        }

        var now = time.GetUtcNow();
        if (await _store.UseLinkAsync(Hash(token.Trim()), now, cancellationToken) is not { } accountId || await _store.FindAsync(accountId, cancellationToken) is not { } account)
        {
            return null;
        }

        var firstTime = account.ActivatedAt is null;
        account = account with { ActivatedAt = account.ActivatedAt ?? now, LastSignInAt = now };
        await _store.SaveAccountAsync(account, cancellationToken);
        if (firstTime)
        {
            await NotifyOperatorAsync(account, now, cancellationToken);
        }

        return account;
    }

    /// <summary>Finds an activated account.</summary>
    /// <param name="accountId">The id from the sign-in cookie.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The account, or null when it was deleted.</returns>
    public async Task<Account?> FindAsync(string accountId, CancellationToken cancellationToken) =>
        await _store.FindAsync(accountId, cancellationToken) is { ActivatedAt: not null } account ? account : null;

    /// <summary>The account's ontologies with their progress.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The ontologies, oldest first.</returns>
    public async Task<IReadOnlyList<OntologySummary>> ListAsync(string accountId, CancellationToken cancellationToken)
    {
        var result = new List<OntologySummary>();
        foreach (var saved in await _store.ListOntologiesAsync(accountId, cancellationToken))
        {
            var schema = await ports.Sessions.ReadArtifactAsync<Pipeline.SessionSchema>(saved.SessionId, SessionArtifact.Schema, cancellationToken);
            var state = await ports.Sessions.ReadArtifactAsync<GuidedSessionState>(saved.SessionId, SessionArtifact.Guided, cancellationToken);
            var completed = state is null ? 0 : Enum.GetValues<GuidedStepKind>().Count(state.IsCompleted);
            result.Add(new OntologySummary(saved.SessionId.Value, saved.Name, saved.SavedAt, schema?.Schema.Tables.Count, Math.Min(completed, StepCount)));
        }

        return result;
    }

    /// <summary>Keeps a session for an account.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="sessionId">The session.</param>
    /// <param name="name">The database name to show.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<SaveOutcome> SaveAsync(string accountId, SessionId sessionId, string name, CancellationToken cancellationToken)
    {
        if (await ports.Sessions.FindAsync(sessionId, cancellationToken) is null)
        {
            return SaveOutcome.NotFound;
        }

        if (await _store.OwnerOfAsync(sessionId, cancellationToken) == accountId)
        {
            return SaveOutcome.Saved;
        }

        if (ports.Capacity.FreeShare() < settings.MinFreeDiskShare)
        {
            LogStorageFull(ports.Capacity.FreeShare());
            return SaveOutcome.StorageFull;
        }

        var cleanName = string.IsNullOrWhiteSpace(name) ? sessionId.Value : Path.GetFileName(name.Trim());
        return await _store.TrySaveOntologyAsync(new SavedOntology(sessionId, accountId, cleanName.Length > MaxNameLength ? cleanName[..MaxNameLength] : cleanName, time.GetUtcNow()), settings.MaxOntologies, cancellationToken);
    }

    /// <summary>Deletes one of the account's ontologies with its session.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when it was the account's.</returns>
    public async Task<bool> DeleteOntologyAsync(string accountId, SessionId sessionId, CancellationToken cancellationToken)
    {
        if (!await _store.RemoveOntologyAsync(accountId, sessionId, cancellationToken))
        {
            return false;
        }

        await ports.Sessions.DeleteAsync(sessionId, cancellationToken);
        return true;
    }

    /// <summary>Deletes an account: its ontologies with their sessions, its links and the address.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task DeleteAccountAsync(string accountId, CancellationToken cancellationToken)
    {
        foreach (var saved in await _store.ListOntologiesAsync(accountId, cancellationToken))
        {
            await ports.Sessions.DeleteAsync(saved.SessionId, cancellationToken);
        }

        await _store.DeleteAccountAsync(accountId, cancellationToken);
    }

    /// <summary>The account that keeps a session, if any.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The account id, or null.</returns>
    public Task<string?> OwnerOfAsync(SessionId sessionId, CancellationToken cancellationToken) => _store.OwnerOfAsync(sessionId, cancellationToken);

    private async Task NotifyOperatorAsync(Account account, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (settings.AdminNotifyEmail.Length == 0)
        {
            return;
        }

        // The sign-in must not depend on this e-mail: any failure is only logged.
        try
        {
            if (!await _store.TryCountEmailAsync(Day(now), settings.DailyEmailBudget, cancellationToken)
                || !await ports.Email.SendAsync(AccountEmails.Activated(settings.AdminNotifyEmail, account.Email, now), cancellationToken))
            {
                LogNotifyFailed(null);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogNotifyFailed(exception);
        }
    }

    private static string NewId() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(IdBytes));

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Day(DateTimeOffset now) => now.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The operator could not be told about an activated account.")]
    private partial void LogNotifyFailed(Exception? exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The data disk is nearly full ({Free:P0} free); no new ontology is saved.")]
    private partial void LogStorageFull(double free);
}
