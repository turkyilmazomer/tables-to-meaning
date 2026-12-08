using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Infrastructure.Sessions;

/// <summary>
/// Connection codes on disk, next to the sessions: <c>agent-codes/{sha256}.json</c> maps a code's hash to its session,
/// and the session keeps the hash (artifact <see cref="SessionArtifact.AgentCode"/>) so it can be revoked. The code
/// itself is never written anywhere. A code dies with its session: resolving it checks that the session still exists.
/// </summary>
internal sealed class FileAgentConnectionStore(ISessionStore sessions, IOptions<SessionStorageOptions> options) : IAgentConnectionStore
{
    private const int CodeBytes = 16;
    private const string FolderName = "agent-codes";

    private readonly string _folder = Path.Combine(options.Value.ResolveRoot(), FolderName);

    public async Task<string> CreateAsync(SessionId sessionId, bool canBuild, CancellationToken cancellationToken)
    {
        await RevokeAsync(sessionId, cancellationToken);
        var code = Convert.ToBase64String(RandomNumberGenerator.GetBytes(CodeBytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var hash = HashOf(code);
        Directory.CreateDirectory(_folder);
        await File.WriteAllTextAsync(IndexPath(hash), JsonSerializer.Serialize(new CodeIndex(sessionId.Value)), cancellationToken);
        await sessions.WriteArtifactAsync(sessionId, SessionArtifact.AgentCode, new CodeHash(hash, canBuild), cancellationToken);
        return code;
    }

    public async Task<AgentConnection?> ResolveAsync(string code, CancellationToken cancellationToken)
    {
        var hash = HashOf(code);
        var path = IndexPath(hash);
        if (!File.Exists(path))
        {
            return null;
        }

        var index = JsonSerializer.Deserialize<CodeIndex>(await File.ReadAllTextAsync(path, cancellationToken));
        if (index is null || !SessionId.TryParse(index.SessionId, out var sessionId))
        {
            return null;
        }

        var stored = await sessions.FindAsync(sessionId, cancellationToken) is null
            ? null
            : await sessions.ReadArtifactAsync<CodeHash>(sessionId, SessionArtifact.AgentCode, cancellationToken);
        if (stored?.Hash != hash)
        {
            // The session expired or got a new code: this code is dead.
            File.Delete(path);
            return null;
        }

        return new AgentConnection(sessionId, stored.CanBuild);
    }

    public async Task RevokeAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        if (await sessions.FindAsync(sessionId, cancellationToken) is null)
        {
            return;
        }

        if (await sessions.ReadArtifactAsync<CodeHash>(sessionId, SessionArtifact.AgentCode, cancellationToken) is { } stored)
        {
            File.Delete(IndexPath(stored.Hash));
            await sessions.WriteArtifactAsync(sessionId, SessionArtifact.AgentCode, new CodeHash(string.Empty, false), cancellationToken);
        }
    }

    public async Task<bool> HasCodeAsync(SessionId sessionId, CancellationToken cancellationToken) =>
        (await GetStatusAsync(sessionId, cancellationToken)).Active;

    public async Task<AgentCodeStatus> GetStatusAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        var stored = await sessions.FindAsync(sessionId, cancellationToken) is null
            ? null
            : await sessions.ReadArtifactAsync<CodeHash>(sessionId, SessionArtifact.AgentCode, cancellationToken);
        var active = stored is { Hash.Length: > 0 } && File.Exists(IndexPath(stored.Hash));
        return new AgentCodeStatus(active, active && stored!.CanBuild);
    }

    private static string HashOf(string code) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(code)));

    private string IndexPath(string hash) => Path.Combine(_folder, hash + ".json");

    private sealed record CodeIndex(string SessionId);

    /// <summary>The session's record of its code: the hash, and whether the code lets the assistant build (false in codes made before building existed).</summary>
    private sealed record CodeHash(string Hash, bool CanBuild = false);
}
