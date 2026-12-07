using System.Net.Mail;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Accounts;

/// <summary>Settings of accounts (section <c>Accounts</c>).</summary>
public sealed class AccountSettings
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Accounts";

    /// <summary>Gets or sets how long a sign-in link works.</summary>
    public TimeSpan LinkLifetime { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Gets or sets how long a signed-in browser stays signed in without activity.</summary>
    public TimeSpan SignInLifetime { get; set; } = TimeSpan.FromDays(30);

    /// <summary>Gets or sets the most ontologies an account keeps.</summary>
    public int MaxOntologies { get; set; } = 3;

    /// <summary>Gets or sets the most sign-in links sent to one address per hour.</summary>
    public int LinksPerAddressPerHour { get; set; } = 3;

    /// <summary>Gets or sets the most e-mails sent per UTC day (the provider's free tier allows 100).</summary>
    public int DailyEmailBudget { get; set; } = 90;

    /// <summary>Gets or sets the free share of the data disk below which no new ontology is saved.</summary>
    public double MinFreeDiskShare { get; set; } = 0.1;

    /// <summary>Gets or sets the public address of the app, for links in e-mails.</summary>
    public string PublicUrl { get; set; } = "http://localhost:8080";

    /// <summary>Gets or sets the address told about every activated account (empty: nobody).</summary>
    public string AdminNotifyEmail { get; set; } = string.Empty;
}

/// <summary>An account: an e-mail address and when it was activated and last used.</summary>
/// <param name="Id">Opaque id.</param>
/// <param name="Email">The normalized address.</param>
/// <param name="CreatedAt">When the first link was asked for.</param>
/// <param name="ActivatedAt">When the first link was used; null until then.</param>
/// <param name="LastSignInAt">When a link was last used.</param>
public sealed record Account(string Id, string Email, DateTimeOffset CreatedAt, DateTimeOffset? ActivatedAt, DateTimeOffset? LastSignInAt);

/// <summary>A sign-in link waiting to be used; only the SHA-256 of its token is stored.</summary>
/// <param name="TokenHash">SHA-256 of the token, hex.</param>
/// <param name="AccountId">The account.</param>
/// <param name="ExpiresAt">When it stops working.</param>
/// <param name="UsedAt">When it was used; null until then.</param>
public sealed record SignInLink(string TokenHash, string AccountId, DateTimeOffset ExpiresAt, DateTimeOffset? UsedAt);

/// <summary>A session kept by an account.</summary>
/// <param name="SessionId">The session.</param>
/// <param name="AccountId">The owner.</param>
/// <param name="Name">The database's file name as uploaded.</param>
/// <param name="SavedAt">When it was saved.</param>
public sealed record SavedOntology(SessionId SessionId, string AccountId, string Name, DateTimeOffset SavedAt);

/// <summary>An e-mail to send.</summary>
/// <param name="To">Recipient.</param>
/// <param name="Subject">Subject.</param>
/// <param name="Text">Plain text body.</param>
/// <param name="Html">HTML body.</param>
public sealed record EmailMessage(string To, string Subject, string Text, string Html);

/// <summary>How a request for a sign-in link went (the response to the browser is the same for all but the last two).</summary>
public enum LinkRequestOutcome
{
    /// <summary>A link was sent.</summary>
    Sent,

    /// <summary>The address is not a valid e-mail address.</summary>
    InvalidEmail,

    /// <summary>Too many links went to this address in the last hour (nothing was sent; the browser is not told).</summary>
    TooManyForAddress,

    /// <summary>The day's e-mail budget is used up.</summary>
    BudgetExhausted,

    /// <summary>The e-mail provider refused or could not be reached.</summary>
    SendFailed,
}

/// <summary>How saving a session to an account went.</summary>
public enum SaveOutcome
{
    /// <summary>Saved (or already saved by this account).</summary>
    Saved,

    /// <summary>No such session.</summary>
    NotFound,

    /// <summary>Another account keeps it.</summary>
    OwnedByOther,

    /// <summary>The account already keeps the most ontologies.</summary>
    QuotaReached,

    /// <summary>The data disk is nearly full.</summary>
    StorageFull,
}

/// <summary>An ontology on the account page.</summary>
/// <param name="SessionId">The session.</param>
/// <param name="Name">The database name.</param>
/// <param name="SavedAt">When it was saved.</param>
/// <param name="Tables">Tables in the database (null while the pipeline runs).</param>
/// <param name="StepsCompleted">Guided steps completed, of six.</param>
public sealed record OntologySummary(string SessionId, string Name, DateTimeOffset SavedAt, int? Tables, int StepsCompleted);

/// <summary>E-mail addresses as the accounts use them.</summary>
public static class EmailAddresses
{
    private const int MaxLength = 254;

    /// <summary>The trimmed, lower-case address, or null when it is not a valid single address.</summary>
    /// <param name="value">What the user typed.</param>
    /// <returns>The normalized address, or null.</returns>
    public static string? Normalize(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length is 0 or > MaxLength || text.Contains(',', StringComparison.Ordinal) || text.Contains(' ', StringComparison.Ordinal))
        {
            return null;
        }

        return MailAddress.TryCreate(text, out var address) && address.Address == text && address.Host.Contains('.', StringComparison.Ordinal)
            ? text.ToLowerInvariant()
            : null;
    }
}
