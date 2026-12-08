using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Samples;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Infrastructure.Sessions;
using TablesToMeaning.Infrastructure.Tests.Fixtures;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Infrastructure.Tests;

public sealed class AgentConnectionStoreTests : IDisposable
{
    private static readonly SampleInfo Chinook = new(
        SampleDatabases.Chinook, "Chinook", "Music store", "MIT", "Luis Rocha", RepositoryPaths.SampleDatabase(SampleDatabases.Chinook));

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("op-agent-codes-");
    private readonly FileSessionStore _sessions;
    private readonly FileAgentConnectionStore _codes;

    public AgentConnectionStoreTests()
    {
        var options = Options.Create(new SessionStorageOptions { Root = _root.FullName });
        _sessions = new FileSessionStore(options, new FakeTimeProvider(DateTimeOffset.UtcNow));
        _codes = new FileAgentConnectionStore(_sessions, options);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_code_resolves_to_its_session_and_only_its_hash_is_on_disk()
    {
        var session = SessionId.New();
        await _sessions.CreateFromSampleAsync(session, Chinook, Token);

        var code = await _codes.CreateAsync(session, false, Token);

        code.Length.ShouldBe(22);
        (await _codes.ResolveAsync(code, Token)).ShouldBe(new AgentConnection(session, false));
        (await _codes.HasCodeAsync(session, Token)).ShouldBeTrue();
        (await _codes.GetStatusAsync(session, Token)).ShouldBe(new AgentCodeStatus(true, false));
        (await _codes.ResolveAsync(code + "x", Token)).ShouldBeNull();
        (await _codes.ResolveAsync("../../etc/passwd", Token)).ShouldBeNull();
        Directory.EnumerateFiles(_root.FullName, "*.json", SearchOption.AllDirectories)
            .Select(File.ReadAllText)
            .ShouldAllBe(content => !content.Contains(code, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_new_code_or_a_revoke_kills_the_old_code()
    {
        var session = SessionId.New();
        await _sessions.CreateFromSampleAsync(session, Chinook, Token);
        var first = await _codes.CreateAsync(session, false, Token);

        var second = await _codes.CreateAsync(session, true, Token);
        var secondConnection = await _codes.ResolveAsync(second, Token);
        var firstAfterNew = await _codes.ResolveAsync(first, Token);
        await _codes.RevokeAsync(session, Token);

        firstAfterNew.ShouldBeNull();
        secondConnection.ShouldBe(new AgentConnection(session, true));
        (await _codes.ResolveAsync(second, Token)).ShouldBeNull();
        (await _codes.HasCodeAsync(session, Token)).ShouldBeFalse();
        (await _codes.GetStatusAsync(session, Token)).ShouldBe(new AgentCodeStatus(false, false));
    }

    [Fact]
    public async Task A_code_dies_with_its_session()
    {
        var session = SessionId.New();
        await _sessions.CreateFromSampleAsync(session, Chinook, Token);
        var code = await _codes.CreateAsync(session, true, Token);

        await _sessions.DeleteAsync(session, Token);

        (await _codes.ResolveAsync(code, Token)).ShouldBeNull();
        (await _codes.HasCodeAsync(session, Token)).ShouldBeFalse();
        await _codes.RevokeAsync(session, Token);
    }

    public void Dispose()
    {
        _sessions.Dispose();
        _root.Delete(recursive: true);
    }
}
