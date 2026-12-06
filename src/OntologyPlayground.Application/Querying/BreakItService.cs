using System.Text.Json;
using OntologyPlayground.Application.Guided;
using OntologyPlayground.Application.Sessions;
using OntologyPlayground.Domain;
using OntologyPlayground.Domain.Guided;
using OntologyPlayground.Domain.Querying;

namespace OntologyPlayground.Application.Querying;

/// <summary>A Break it request: a question and the decisions to change for a what-if run (the session is not changed).</summary>
/// <param name="QuestionId">A ready-made question.</param>
/// <param name="AskedId">A question asked earlier in this session.</param>
/// <param name="ScenarioId">A prepared scenario (its changes are used when <paramref name="Changes"/> is empty).</param>
/// <param name="Changes">The decisions to change.</param>
public sealed record BreakRequest(string? QuestionId, string? AskedId, string? ScenarioId, IReadOnlyList<DecisionChange>? Changes);

/// <summary>The same question before and after a what-if change.</summary>
/// <param name="Question">The question.</param>
/// <param name="Before">With the session's ontology.</param>
/// <param name="After">With the changed ontology; null when a model is needed and none is available.</param>
/// <param name="NeedsModel">The change needs a new query, and no key or free question is available.</param>
/// <param name="Marks">What the change does to later decisions.</param>
/// <param name="ChangedElements">Ontology elements of the answer that the change affects.</param>
/// <param name="ResultChanged">The result differs.</param>
public sealed record BreakView(string Question, TraceView Before, TraceView? After, bool NeedsModel, IReadOnlyList<ImpactMark> Marks, IReadOnlyList<string> ChangedElements, bool ResultChanged);

/// <summary>
/// Step 6. Runs a question again with changed decisions on a copy of the session's decisions. No model is needed when
/// the answer does not depend on the change, when only metric definitions changed (the macros are expanded again), or
/// when a prepared scenario matches; otherwise a key or a free question is needed.
/// </summary>
public sealed class BreakItService(QuerySessions sessions, ModelAnswers models, QueryServices services)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Runs the what-if.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="request">The question and the changes.</param>
    /// <param name="access">Key or quota.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Before and after, or a failure.</returns>
    public async Task<GuidedResult<BreakView>> BreakAsync(SessionId sessionId, BreakRequest request, ModelAccess access, CancellationToken cancellationToken)
    {
        var (outcome, session) = await sessions.LoadAsync(sessionId, cancellationToken);
        if (session is null)
        {
            return GuidedResult.Failure<BreakView>(outcome);
        }

        var (scenario, changes) = ChangesOf(session, request);
        var (whatIf, marks, error) = ApplyChanges(session.World, changes);
        var (question, before) = error is null ? await BeforeAsync(session, request, cancellationToken) : (null, null);
        if (before is null)
        {
            return GuidedResult.Failure<BreakView>(GuidedOutcome.InvalidAnswer, error ?? "Ask the question first, then break it.");
        }

        var world = await services.BuildWorldAsync(session, whatIf!, cancellationToken);
        var prepared = Prepared(session, scenario, changes, question, before);
        var (after, failure) = await AfterAsync(before, prepared, world, access, cancellationToken);
        if (failure == GuidedOutcome.ProviderFailed)
        {
            return GuidedResult.Failure<BreakView>(failure.Value);
        }

        before = (await services.WithVerdictAsync(session, session.World, question, before, cancellationToken))!;
        after = await services.WithVerdictAsync(session, world, question, after, cancellationToken);
        var changed = TraceResolver.Changed(before.Trace, world);
        return GuidedResult.Success(new BreakView(before.Trace.Question, before, after, after is null, marks, changed, ResultChanged(before.Trace, after?.Trace)));
    }

    private static (BreakScenario? Scenario, IReadOnlyList<DecisionChange> Changes) ChangesOf(QuerySession session, BreakRequest request)
    {
        var scenario = request.ScenarioId is null ? null : session.Questions?.FindScenario(request.ScenarioId);
        return (scenario, request.Changes is { Count: > 0 } given ? given : scenario?.Changes ?? []);
    }

    /// <summary>The precomputed trace of a scenario, when the request is exactly the scenario and the session's answer is the precomputed one.</summary>
    private static PrecomputedScenario? Prepared(QuerySession session, BreakScenario? scenario, IReadOnlyList<DecisionChange> changes, SampleQuestion? question, TraceView before)
    {
        if (scenario is null || question is null || before.Freshness != TraceFreshness.Current || !SameChanges(scenario.Changes, changes))
        {
            return null;
        }

        return session.Precomputed?.Scenarios.FirstOrDefault(candidate => candidate.ScenarioId == scenario.Id && candidate.QuestionId == question.Id);
    }

    /// <summary>Applies the changes one by one to a copy of the decisions (completed steps 1–4 only).</summary>
    /// <param name="world">The session's world.</param>
    /// <param name="changes">The changes.</param>
    /// <returns>The changed decisions and the marks, or why a change is not valid.</returns>
    public static (GuidedSessionState? State, IReadOnlyList<ImpactMark> Marks, string? Error) ApplyChanges(QueryWorld world, IReadOnlyList<DecisionChange> changes)
    {
        if (changes.Count == 0)
        {
            return (null, [], "Choose a decision to change.");
        }

        var state = world.State;
        var marks = new List<ImpactMark>();
        foreach (var change in changes)
        {
            var (decision, error) = Validate(world, state, change);
            if (decision is null)
            {
                return (null, [], error);
            }

            var (next, caused) = DecisionImpact.Apply(world.Schema, state, decision);
            state = next;
            marks.AddRange(caused);
        }

        return (state, marks, null);
    }

    private static (Decision? Decision, string? Error) Validate(QueryWorld world, GuidedSessionState state, DecisionChange change)
    {
        if (!GuidedSessionState.DecisionSteps.Contains(change.Step) || !state.IsCompleted(change.Step))
        {
            return (null, "Only decisions of completed steps 1 to 4 can be changed.");
        }

        var item = GuidedItemCatalog.ItemsFor(change.Step, world.Schema, state).FirstOrDefault(candidate => candidate.TargetId == change.TargetId);
        var error = item is null ? $"No item {change.TargetId} in step {change.Step}." : AnswerValidator.Validate(change.Step, item, change.Value, world.Schema);
        if (error is not null)
        {
            return (null, error);
        }

        var value = AnswerValidator.Normalize(change.Value);
        var existing = state.Find(change.Step, change.TargetId);
        var provenance = new Provenance(ProvenanceKind.UserEdited, null, [new Evidence("break-it", "Changed in Break it.")], null);
        return (new Decision(change.Step, change.TargetId, value, existing?.FirstValue ?? value, existing?.Skipped ?? false, provenance), null);
    }

    /// <summary>The question's trace with the session's ontology: precomputed for ready-made questions, else from the history.</summary>
    private async Task<(SampleQuestion? Question, TraceView? Before)> BeforeAsync(QuerySession session, BreakRequest request, CancellationToken cancellationToken)
    {
        var history = await sessions.HistoryAsync(session.Workspace.Id, cancellationToken);
        var (question, asked) = Find(session, request, history);
        var stored = PrecomputedTrace(session, question) ?? asked?.Ontology.Trace;
        return stored is null ? (question, null) : (question, await services.Resolver.ResolveAsync(stored, session.World, cancellationToken));
    }

    private static (SampleQuestion? Question, AnswerView? Asked) Find(QuerySession session, BreakRequest request, List<AnswerView> history)
    {
        var question = request.QuestionId is null ? null : session.Questions?.Find(request.QuestionId);
        var asked = request.AskedId is not null
            ? history.LastOrDefault(answer => answer.Id == request.AskedId)
            : history.LastOrDefault(answer => question is not null && answer.QuestionId == question.Id);
        return (question ?? QuestionOf(session, asked), asked);
    }

    private static SampleQuestion? QuestionOf(QuerySession session, AnswerView? asked) =>
        asked?.QuestionId is { } id ? session.Questions?.Find(id) : null;

    private static QueryTrace? PrecomputedTrace(QuerySession session, SampleQuestion? question) =>
        question is null ? null : session.Precomputed?.Find(question.Id)?.Ontology;

    /// <summary>The trace with the changed ontology: prepared, recomputed without a model, or generated.</summary>
    private async Task<(TraceView? After, GuidedOutcome? Failure)> AfterAsync(TraceView before, PrecomputedScenario? prepared, QueryWorld world, ModelAccess access, CancellationToken cancellationToken)
    {
        if (prepared is not null)
        {
            return (await services.Resolver.ResolveAsync(prepared.Trace, world, cancellationToken), null);
        }

        var changed = TraceResolver.Changed(before.Trace, world);
        if (changed.All(id => world.MacroIdOf(id) is not null))
        {
            return (await services.Resolver.ResolveAsync(before.Trace, world, cancellationToken), null);
        }

        var (live, _, failure) = await models.AnswerAsync(world, before.Trace.Question, false, access, cancellationToken);
        return (live, failure);
    }

    private static bool SameChanges(IReadOnlyList<DecisionChange> left, IReadOnlyList<DecisionChange> right) =>
        left.Count == right.Count && left.Zip(right).All(pair => pair.First.Step == pair.Second.Step && pair.First.TargetId == pair.Second.TargetId && Canonical(pair.First.Value) == Canonical(pair.Second.Value));

    private static string Canonical(DecisionValue value)
    {
        var normalized = AnswerValidator.Normalize(value);
        return JsonSerializer.Serialize(normalized.Metric is null ? normalized : normalized with { Metric = normalized.Metric with { Result = null } }, Json);
    }

    private static bool ResultChanged(QueryTrace before, QueryTrace? after) => (before.Result, after?.Result) switch
    {
        (null, null) => before.Outcome != after?.Outcome,
        ({ } left, { } right) => !ResultComparer.Compare(left.ToTable(), right.ToTable()).Matched,
        _ => true,
    };
}
