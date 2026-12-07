using TablesToMeaning.Application.Accounts;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Ports;

/// <summary>Accounts, sign-in links, saved ontologies and the daily e-mail count.</summary>
public interface IAccountStore
{
    /// <summary>Finds an account by its normalized address.</summary>
    /// <param name="email">The address.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The account, or null.</returns>
    Task<Account?> FindByEmailAsync(string email, CancellationToken cancellationToken);

    /// <summary>Finds an account by id.</summary>
    /// <param name="accountId">The id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The account, or null.</returns>
    Task<Account?> FindAsync(string accountId, CancellationToken cancellationToken);

    /// <summary>Adds or replaces an account.</summary>
    /// <param name="account">The account.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    Task SaveAccountAsync(Account account, CancellationToken cancellationToken);

    /// <summary>Deletes an account with its links and saved ontologies (not the sessions themselves).</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    Task DeleteAccountAsync(string accountId, CancellationToken cancellationToken);

    /// <summary>Stores a new sign-in link.</summary>
    /// <param name="link">The link.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    Task AddLinkAsync(SignInLink link, CancellationToken cancellationToken);

    /// <summary>Marks a link used if it exists, is unused and has not expired; atomic, so a link works once.</summary>
    /// <param name="tokenHash">SHA-256 of the token.</param>
    /// <param name="now">The time.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The account id, or null.</returns>
    Task<string?> UseLinkAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Counts links created for an account since a time.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="since">The time.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The count.</returns>
    Task<int> CountLinksSinceAsync(string accountId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Counts one e-mail for a UTC day if the day is under the budget.</summary>
    /// <param name="day">The day, yyyy-MM-dd.</param>
    /// <param name="budget">The most e-mails of a day.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when counted; false when the budget is used up.</returns>
    Task<bool> TryCountEmailAsync(string day, int budget, CancellationToken cancellationToken);

    /// <summary>The saved ontologies of an account, oldest first.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The ontologies.</returns>
    Task<IReadOnlyList<SavedOntology>> ListOntologiesAsync(string accountId, CancellationToken cancellationToken);

    /// <summary>Saves a session for an account unless another account keeps it or the account is at its limit; atomic.</summary>
    /// <param name="ontology">The ontology.</param>
    /// <param name="maxPerAccount">The limit.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    Task<SaveOutcome> TrySaveOntologyAsync(SavedOntology ontology, int maxPerAccount, CancellationToken cancellationToken);

    /// <summary>Removes a saved ontology of an account.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when it was the account's.</returns>
    Task<bool> RemoveOntologyAsync(string accountId, SessionId sessionId, CancellationToken cancellationToken);

    /// <summary>The account that keeps a session, if any.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The account id, or null.</returns>
    Task<string?> OwnerOfAsync(SessionId sessionId, CancellationToken cancellationToken);

    /// <summary>Every saved session (the cleanup keeps them).</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The sessions.</returns>
    Task<IReadOnlySet<SessionId>> AllSavedAsync(CancellationToken cancellationToken);
}

/// <summary>Sends e-mail.</summary>
public interface IEmailSender
{
    /// <summary>Sends one e-mail.</summary>
    /// <param name="message">The e-mail.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the provider accepted it.</returns>
    Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

/// <summary>How full the disk with the saved data is.</summary>
public interface IStorageCapacity
{
    /// <summary>The free share of the data disk, 0 to 1.</summary>
    /// <returns>The share.</returns>
    double FreeShare();
}
