using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Infrastructure.Sessions;

namespace TablesToMeaning.Infrastructure.Tests;

public sealed class InMemorySessionEventFeedTests
{
    private readonly InMemorySessionEventFeed _feed = new();
    private readonly SessionId _session = SessionId.New();

    [Fact]
    public void Assigns_increasing_sequence_numbers_per_session()
    {
        var first = _feed.Publish(_session, Started(PipelineStage.Ingest));
        var second = _feed.Publish(_session, Started(PipelineStage.Schema));
        var other = _feed.Publish(SessionId.New(), Started(PipelineStage.Ingest));

        (first.Sequence, second.Sequence, other.Sequence).ShouldBe((1L, 2L, 1L));
    }

    [Fact]
    public async Task Late_subscribers_receive_history_then_live_events_until_the_terminal_event()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        _feed.Publish(_session, Started(PipelineStage.Ingest));
        var reading = _feed.SubscribeAsync(_session, cancellationToken).ToListAsync(cancellationToken).AsTask();

        _feed.Publish(_session, Started(PipelineStage.Schema));
        _feed.Publish(_session, new PipelineEvent(0, PipelineEventKind.PipelineCompleted, null, DateTimeOffset.UnixEpoch));
        _feed.Publish(_session, Started(PipelineStage.Profile));

        var received = await reading.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        received.Select(pipelineEvent => pipelineEvent.Sequence).ShouldBe([1L, 2L, 3L]);
        received[^1].Kind.ShouldBe(PipelineEventKind.PipelineCompleted);
    }

    [Fact]
    public async Task Subscribing_after_completion_replays_the_full_history_and_ends()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        _feed.Publish(_session, Started(PipelineStage.Ingest));
        _feed.Publish(_session, new PipelineEvent(0, PipelineEventKind.StageFailed, PipelineStage.Ingest, DateTimeOffset.UnixEpoch, Message: "bad file"));

        var received = await _feed.SubscribeAsync(_session, cancellationToken).ToListAsync(cancellationToken);

        received.Count.ShouldBe(2);
        received[^1].Message.ShouldBe("bad file");
    }

    private static PipelineEvent Started(PipelineStage stage) =>
        new(0, PipelineEventKind.StageStarted, stage, DateTimeOffset.UnixEpoch);
}
