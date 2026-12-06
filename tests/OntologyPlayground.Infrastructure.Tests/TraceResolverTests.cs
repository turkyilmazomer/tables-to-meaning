using OntologyPlayground.Application.Querying;
using OntologyPlayground.Infrastructure.Tests.Fixtures;
using OntologyPlayground.Tests.Shared;

namespace OntologyPlayground.Infrastructure.Tests;

/// <summary>Stored traces brought to a changed ontology without a model: rerun, re-expanded macros, or stale.</summary>
public sealed class TraceResolverTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reruns_unchanged_traces_and_expands_changed_metrics_again()
    {
        var world = await QueryWorlds.GetAsync(SampleDatabases.Aero);
        var llm = new ScriptedLlm(call => call.IsLinking
            ? ScriptedLlm.Links(("on time", "metric.on-time-performance"), ("flight legs", "FLT_LEG"))
            : ScriptedLlm.Sql("SELECT ROUND({{metric:on-time-performance}}, 2) AS on_time FROM FLT_LEG"));
        var stored = await QueryWorlds.Answering().AnswerAsync(world, "What percentage of flight legs departed on time?", QueryCondition.Ontology, llm, Token);
        var scenario = QueryWorlds.Questions(SampleDatabases.Aero).FindScenario("on-time-zero")!;
        var broken = await QueryWorlds.BuildAsync(SampleDatabases.Aero, BreakItService.ApplyChanges(world, scenario.Changes).State);
        var resolver = new TraceResolver(QueryWorlds.Answering());

        var same = await resolver.ResolveAsync(stored with { Result = null }, world, Token);
        var recomputed = await resolver.ResolveAsync(stored, broken, Token);

        stored.Result!.Rows[0][0].ShouldBe(80.17);
        same.Freshness.ShouldBe(TraceFreshness.Current);
        same.Trace.Result!.Rows[0][0].ShouldBe(80.17);
        recomputed.Freshness.ShouldBe(TraceFreshness.Recomputed);
        recomputed.ChangedElements.ShouldBe(["metric.on-time-performance"]);
        recomputed.Trace.Result!.Rows[0][0].ShouldBe(71.56);
        recomputed.Trace.Sql.ShouldNotBeNull().ShouldContain("DLY_MIN = 0");
        TraceResolver.Changed(recomputed.Trace, broken).ShouldBeEmpty();
    }

    [Fact]
    public async Task Marks_traces_stale_when_a_relationship_they_use_changed()
    {
        var world = await QueryWorlds.GetAsync(SampleDatabases.Aero);
        var llm = new ScriptedLlm(call => call.IsLinking
            ? ScriptedLlm.Links(("airports", "STN"), ("departing", "FLT.departsFrom"), ("flight legs", "FLT_LEG"))
            : ScriptedLlm.Sql("SELECT s.STN_NM, COUNT(*) AS departures FROM FLT_LEG l JOIN FLT f ON f.FLT_NO = l.FLT_NO JOIN STN s ON s.STN_CD = f.DEP_STN GROUP BY s.STN_CD ORDER BY departures DESC LIMIT 5"));
        var stored = await QueryWorlds.Answering().AnswerAsync(world, "Which five airports had the most departing flight legs?", QueryCondition.Ontology, llm, Token);
        var scenario = QueryWorlds.Questions(SampleDatabases.Aero).FindScenario("stations-swapped")!;
        var broken = await QueryWorlds.BuildAsync(SampleDatabases.Aero, BreakItService.ApplyChanges(world, scenario.Changes).State);

        var view = await new TraceResolver(QueryWorlds.Answering()).ResolveAsync(stored, broken, Token);

        view.Freshness.ShouldBe(TraceFreshness.Stale);
        view.ChangedElements.ShouldContain("FLT.departsFrom");
        view.Trace.ShouldBe(stored);
    }
}
