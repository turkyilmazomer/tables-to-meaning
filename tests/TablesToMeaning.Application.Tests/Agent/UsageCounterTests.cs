using Microsoft.Extensions.Time.Testing;
using TablesToMeaning.Application.Usage;

namespace TablesToMeaning.Application.Tests.Agent;

public sealed class UsageCounterTests
{
    [Fact]
    public void Counts_by_day_from_a_fixed_set_of_keys_and_keeps_ninety_days()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 7, 23, 0, 0, TimeSpan.Zero));
        var counter = new UsageCounter(time);

        counter.Add(UsageCounter.AgentSample("chinook"));
        counter.Add(UsageCounter.AgentClient("claude-ai"));
        counter.Add(UsageCounter.AgentClient("something-typed-by-a-client"));
        time.Advance(TimeSpan.FromHours(2));
        counter.Add(UsageCounter.AgentQueryRan);

        var days = counter.Snapshot();
        days.Select(day => day.Date).ShouldBe(["2026-12-07", "2026-12-08"]);
        days[0].Counts["mcp.contexts.sample.chinook"].ShouldBe(1);
        days[0].Counts["mcp.clients.claude-ai"].ShouldBe(1);
        days[0].Counts["mcp.clients.other"].ShouldBe(1);
        days[1].Counts["mcp.queries.ran"].ShouldBe(1);
        counter.Dirty.ShouldBeTrue();
        counter.MarkSaved();
        counter.Dirty.ShouldBeFalse();

        time.Advance(TimeSpan.FromDays(UsageCounter.RetentionDays));
        counter.Add(UsageCounter.AppUpload);
        counter.Snapshot().Select(day => day.Date).ShouldNotContain("2026-12-07");
    }

    [Fact]
    public void Stored_counts_are_added_to_the_ones_counted_since_start_up()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero));
        var counter = new UsageCounter(time);
        counter.Add(UsageCounter.AppSample("aero"));

        counter.Load([
            new UsageDay("2026-12-07", new Dictionary<string, long>(StringComparer.Ordinal) { ["app.sessions.sample.aero"] = 4 }),
            new UsageDay("2026-12-06", new Dictionary<string, long>(StringComparer.Ordinal) { [UsageCounter.AgentSession] = 2 }),
            new UsageDay("2026-01-01", new Dictionary<string, long>(StringComparer.Ordinal) { [UsageCounter.AgentSession] = 9 }),
        ]);

        var days = counter.Snapshot();
        days.Select(day => day.Date).ShouldBe(["2026-12-06", "2026-12-07"]);
        days[1].Counts["app.sessions.sample.aero"].ShouldBe(5);
    }
}
