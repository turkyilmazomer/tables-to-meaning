using Microsoft.Extensions.Time.Testing;
using TablesToMeaning.Application.Agent;
using TablesToMeaning.Application.Querying;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Tests.Agent;

public sealed class AgentLimitsTests
{
    private static AgentCaller Caller(string? session) => new(session, "https://example.test");

    [Fact]
    public void Two_MCP_sessions_from_the_same_address_never_use_up_each_others_queries()
    {
        var time = new FakeTimeProvider();
        var limiter = new AgentRateLimiter(new AgentSettings { QueriesPerSessionPerMinute = 2, QueriesPerContextPerMinute = 100 }, time);

        limiter.Acquire(AgentAction.Query, Caller("A"), "ctx-a");
        limiter.Acquire(AgentAction.Query, Caller("A"), "ctx-a");
        var refused = Should.Throw<AgentToolException>(() => limiter.Acquire(AgentAction.Query, Caller("A"), "ctx-a"));

        Should.NotThrow(() => limiter.Acquire(AgentAction.Query, Caller("B"), "ctx-b"));
        Should.NotThrow(() => limiter.Acquire(AgentAction.Query, Caller("B"), "ctx-b"));
        refused.Error.Code.ShouldBe("agent.rate");
        refused.Error.Parameters["scope"].ShouldBe("MCP session");
    }

    [Fact]
    public void Without_an_MCP_session_the_context_is_the_unit_and_a_new_minute_starts_over()
    {
        var time = new FakeTimeProvider();
        var limiter = new AgentRateLimiter(new AgentSettings { QueriesPerContextPerMinute = 1 }, time);

        limiter.Acquire(AgentAction.Query, Caller(null), "ctx-1");
        var refused = Should.Throw<AgentToolException>(() => limiter.Acquire(AgentAction.Query, Caller(null), "ctx-1"));
        Should.NotThrow(() => limiter.Acquire(AgentAction.Query, Caller(null), "ctx-2"));
        time.Advance(TimeSpan.FromMinutes(1));

        Should.NotThrow(() => limiter.Acquire(AgentAction.Query, Caller(null), "ctx-1"));
        refused.Error.Parameters["scope"].ShouldBe("context");
    }

    [Fact]
    public void The_server_wide_ceiling_applies_to_everyone_and_a_refused_call_costs_nothing()
    {
        var limiter = new AgentRateLimiter(new AgentSettings { GlobalQueriesPerMinute = 2, QueriesPerSessionPerMinute = 1 }, new FakeTimeProvider());

        limiter.Acquire(AgentAction.Query, Caller("A"), "ctx-a");
        Should.Throw<AgentToolException>(() => limiter.Acquire(AgentAction.Query, Caller("A"), "ctx-a"));
        limiter.Acquire(AgentAction.Query, Caller("B"), "ctx-b");
        var busy = Should.Throw<AgentToolException>(() => limiter.Acquire(AgentAction.Query, Caller("C"), "ctx-c"));

        busy.Error.Code.ShouldBe("agent.busy");
    }

    [Fact]
    public void Opening_contexts_has_its_own_limits()
    {
        var limiter = new AgentRateLimiter(new AgentSettings { OpensPerSessionPerMinute = 1, GlobalOpensPerMinute = 2 }, new FakeTimeProvider());

        limiter.Acquire(AgentAction.Open, Caller("A"), null);
        Should.Throw<AgentToolException>(() => limiter.Acquire(AgentAction.Open, Caller("A"), null)).Error.Parameters["action"].ShouldBe("open");
        limiter.Acquire(AgentAction.Call, Caller("A"), "ctx-a");
        limiter.Acquire(AgentAction.Open, Caller("B"), null);
        Should.Throw<AgentToolException>(() => limiter.Acquire(AgentAction.Open, Caller("C"), null)).Error.Code.ShouldBe("agent.busy");
    }

    [Fact]
    public void Contexts_expire_are_capped_and_close_with_their_session()
    {
        var time = new FakeTimeProvider();
        var contexts = new AgentContexts(new AgentSettings { MaxContexts = 2, ContextLifetime = TimeSpan.FromHours(1) }, time);
        var session = SessionId.New();

        var sample = contexts.Open(AgentContextKind.Sample, "chinook", null);
        var own = contexts.Open(AgentContextKind.Session, null, session);
        var full = Should.Throw<AgentToolException>(() => contexts.Open(AgentContextKind.Sample, "aero", null));

        contexts.Get(sample.Id).ShouldBeSameAs(sample);
        contexts.FindByWatch(sample.WatchId!).ShouldBeSameAs(sample);
        own.WatchId.ShouldBeNull();
        sample.Id.ShouldStartWith("ctx_");
        sample.WatchId.ShouldNotBe(sample.Id);
        full.Error.Code.ShouldBe("agent.busy");
        contexts.CloseSession(session);
        Should.Throw<AgentToolException>(() => contexts.Get(own.Id)).Error.Code.ShouldBe("agent.codeInvalid");
        time.Advance(TimeSpan.FromHours(1));
        contexts.FindByWatch(sample.WatchId!).ShouldBeNull();
        Should.Throw<AgentToolException>(() => contexts.Get(sample.Id));
        contexts.Count.ShouldBe(0);
        Should.Throw<AgentToolException>(() => contexts.Get(null));
    }

    [Fact]
    public void A_sample_context_keeps_its_latest_answers()
    {
        var context = new AgentContext("ctx_x", "w", AgentContextKind.Sample, "chinook", null, DateTimeOffset.UnixEpoch);
        static AnswerView Answer(string id, string question) => new(id, null, question, null!, null, DateTimeOffset.UnixEpoch, AnswerView.AgentSource);

        context.Upsert(Answer("a1", "one"), 2);
        context.Upsert(Answer("a2", "two"), 2);
        context.Upsert(Answer("a1", "one again"), 2);
        context.Upsert(Answer("a3", "three"), 2);

        context.Answers().Select(answer => answer.Question).ShouldBe(["two", "three"]);
    }

    [Fact]
    public async Task The_feed_sends_an_answer_only_to_the_subscribers_of_its_key()
    {
        var feed = new AgentActivityFeed();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session = SessionId.New();
        await using var watching = feed.SubscribeAsync(AgentActivityFeed.SessionKey(session), cancellation.Token).GetAsyncEnumerator(cancellation.Token);
        var next = watching.MoveNextAsync();

        feed.Publish(AgentActivityFeed.WatchKey("other"), new AnswerView("x", null, "elsewhere", null!, null, DateTimeOffset.UnixEpoch));
        feed.Publish(AgentActivityFeed.SessionKey(session), new AnswerView("q1", null, "mine", null!, null, DateTimeOffset.UnixEpoch, AnswerView.AgentSource));

        (await next).ShouldBeTrue();
        watching.Current.ShouldBeOfType<AnswerView>().Question.ShouldBe("mine");
    }
}
