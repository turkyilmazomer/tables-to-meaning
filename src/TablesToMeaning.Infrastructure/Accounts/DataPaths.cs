using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using TablesToMeaning.Infrastructure.Sessions;

namespace TablesToMeaning.Infrastructure.Accounts;

/// <summary>
/// Where data that must outlive a deploy lives: <c>Data:Root</c> (a volume in production), or the sessions folder when
/// it is not set (development and tests).
/// </summary>
public sealed class DataPaths(IConfiguration configuration, IOptions<SessionStorageOptions> sessions)
{
    /// <summary>Gets the root folder.</summary>
    public string Root { get; } = configuration["Data:Root"] is { Length: > 0 } root ? Path.GetFullPath(root) : sessions.Value.ResolveRoot();

    /// <summary>Gets the accounts database.</summary>
    public string AccountsDatabase => Path.Combine(Root, "accounts", "accounts.db");

    /// <summary>Gets the folder of the keys that protect sign-in cookies.</summary>
    public string Keys => Path.Combine(Root, "keys");
}
