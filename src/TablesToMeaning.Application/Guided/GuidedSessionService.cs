using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Application.Suggestions;
using TablesToMeaning.Domain;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Guided.Rules;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Suggestions;

namespace TablesToMeaning.Application.Guided;

/// <summary>Loads guided context, applies answers and keeps the ontology artifacts in step with the decisions.</summary>
public sealed class GuidedSessionService(
    ISessionStore store,
    SuggestionMerger suggestions,
    IWalkthroughRepository walkthroughs,
    IOntologyProjector projector,
    PipelineSettings settings,
    SessionLocks locks,
    GuidedDataAccess access)
{
    /// <summary>Most metrics a user can add in step 4.</summary>
    public const int MaxCustomMetrics = 10;

    private const string WalkthroughRationale = "Walkthrough answer applied by Auto mode without user review.";

    private readonly StepViewBuilder _views = new(suggestions);

    /// <summary>Returns a step view.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="step">The step.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The step view or a failure.</returns>
    public async Task<GuidedResult<StepView>> GetStepAsync(SessionId sessionId, GuidedStepKind step, CancellationToken cancellationToken)
    {
        var (outcome, context) = await LoadAsync(sessionId, cancellationToken);
        if (context is null)
        {
            return GuidedResult.Failure<StepView>(outcome);
        }

        var status = StepViewBuilder.StatusOf(context.State, step);
        return status is StepStatus.Locked or StepStatus.Unavailable
            ? GuidedResult.Failure<StepView>(GuidedOutcome.StepNotAvailable)
            : GuidedResult.Success(_views.BuildStep(context, step));
    }

    /// <summary>The rules' suggestion for every item of a step, before any answer (for the assistant's build tools).</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="step">The step.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The step view and the suggestion of each item, or a failure.</returns>
    public async Task<GuidedResult<StepSuggestions>> GetStepSuggestionsAsync(SessionId sessionId, GuidedStepKind step, CancellationToken cancellationToken)
    {
        var (outcome, context) = await LoadAsync(sessionId, cancellationToken);
        if (context is null)
        {
            return GuidedResult.Failure<StepSuggestions>(outcome);
        }

        var status = StepViewBuilder.StatusOf(context.State, step);
        if (status is StepStatus.Locked or StepStatus.Unavailable)
        {
            return GuidedResult.Failure<StepSuggestions>(GuidedOutcome.StepNotAvailable);
        }

        var items = GuidedItemCatalog.ItemsFor(step, context.Schema.Schema, context.State);
        var rules = items.ToDictionary(
            item => item.TargetId,
            item => suggestions.Suggest(step, item, context.Schema.Schema, context.State, context.Llm).Rule,
            StringComparer.Ordinal);
        return GuidedResult.Success(new StepSuggestions(_views.BuildStep(context, step), rules));
    }

    /// <summary>Records the user's answer for an item and returns the revealed item.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="step">The step.</param>
    /// <param name="targetId">The item.</param>
    /// <param name="answer">The answer.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="actor">Who decides: the user, or the user's AI assistant (recorded as such and not scored).</param>
    /// <returns>The item view with its suggestion and notes, or a failure.</returns>
    public async Task<GuidedResult<StepItemView>> SubmitAsync(SessionId sessionId, GuidedStepKind step, string targetId, DecisionValue answer, CancellationToken cancellationToken, DecisionActor actor = DecisionActor.User)
    {
        if (step == GuidedStepKind.DefineMetrics && answer.Metric is { } metric)
        {
            var (computed, error) = await ComputeAsync(sessionId, metric, cancellationToken);
            if (error is not null)
            {
                return error;
            }

            answer = answer with { Metric = computed };
        }

        return await MutateItemAsync(sessionId, step, targetId, (context, item) => Decide(context, item, step, targetId, answer, actor), cancellationToken);
    }

    private (Decision? Decision, string? Error) Decide(GuidedContext context, GuidedItem item, GuidedStepKind step, string targetId, DecisionValue answer, DecisionActor actor)
    {
        var validation = AnswerValidator.Validate(step, item, answer, context.Schema.Schema);
        if (validation is not null)
        {
            return (null, validation);
        }

        var normalized = AnswerValidator.Normalize(answer);
        var value = normalized.Metric is { } metric ? normalized with { Metric = metric with { Result = answer.Metric!.Result } } : normalized;
        var existing = context.State.Find(step, targetId);
        var provenance = actor == DecisionActor.Assistant ? AssistantProvenance(step) : UserProvenance(context, item, step, value);

        // The assistant's decision is never scored: a first answer by the assistant counts as skipped.
        var skipped = existing?.Skipped ?? actor == DecisionActor.Assistant;
        return (new Decision(step, targetId, value, existing?.FirstValue ?? value, skipped, provenance), null);
    }

    private static Provenance AssistantProvenance(GuidedStepKind step) =>
        new(ProvenanceKind.AgentDecided, null, [new Evidence("agent-decision", $"Decided by the user's AI assistant in step {step}.")], null);

    private Provenance UserProvenance(GuidedContext context, GuidedItem item, GuidedStepKind step, DecisionValue value)
    {
        var pair = suggestions.Suggest(step, item, context.Schema.Schema, context.State, context.Llm);
        var accepted = DecisionMatcher.Match(step, value, context.WithMetricValue(pair.Rule.ProposedValue)).IsMatch
            || (pair.Llm is not null && DecisionMatcher.Match(step, value, pair.Llm.ProposedValue).IsMatch);
        var kind = accepted ? ProvenanceKind.UserAccepted : ProvenanceKind.UserEdited;
        return new Provenance(kind, null, [new Evidence("guided-decision", $"Decided by the user in step {step}.")], null);
    }

    /// <summary>Adds a metric of the user's own to step 4 (not scored).</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="metric">The definition.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The new item, or a failure.</returns>
    public async Task<GuidedResult<StepItemView>> AddMetricAsync(SessionId sessionId, MetricValue metric, CancellationToken cancellationToken)
    {
        var validation = AnswerValidator.ValidateMetric(metric);
        if (validation is not null)
        {
            return GuidedResult.Failure<StepItemView>(GuidedOutcome.InvalidAnswer, validation);
        }

        var (computed, error) = await ComputeAsync(sessionId, metric, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        using var gate = await locks.AcquireAsync(sessionId, cancellationToken);
        var (outcome, context) = await LoadAsync(sessionId, cancellationToken);
        if (context is null)
        {
            return GuidedResult.Failure<StepItemView>(outcome);
        }

        var stepOutcome = CheckEditable(context.State, GuidedStepKind.DefineMetrics);
        var custom = context.State.Decisions.Count(decision => decision.Step == GuidedStepKind.DefineMetrics && decision.TargetId.StartsWith(MetricRules.CustomPrefix, StringComparison.Ordinal));
        if (stepOutcome != GuidedOutcome.Ok || custom >= MaxCustomMetrics)
        {
            return stepOutcome != GuidedOutcome.Ok
                ? GuidedResult.Failure<StepItemView>(stepOutcome)
                : GuidedResult.Failure<StepItemView>(GuidedOutcome.InvalidAnswer, $"You can add up to {MaxCustomMetrics} metrics.");
        }

        var targetId = MetricRules.CustomPrefix + (custom + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var normalized = AnswerValidator.Normalize(new DecisionValue(Metric: metric)).Metric! with { Result = computed!.Result };
        var value = new DecisionValue(Metric: normalized);
        var provenance = new Provenance(ProvenanceKind.UserEdited, null, [new Evidence("guided-decision", "Metric added by the user in step 4.")], null);
        context = context with { State = context.State.WithDecision(new Decision(GuidedStepKind.DefineMetrics, targetId, value, value, false, provenance)) };
        await SaveAsync(context, cancellationToken);
        var item = GuidedItemCatalog.ItemsFor(GuidedStepKind.DefineMetrics, context.Schema.Schema, context.State).First(candidate => candidate.TargetId == targetId);
        return GuidedResult.Success(_views.BuildItem(context, GuidedStepKind.DefineMetrics, item));
    }

    /// <summary>Computes a metric definition without saving it (the editor's "Check").</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="grain">The grain table.</param>
    /// <param name="expression">The expression.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The value and query, or why there is none; a failure when step 3 is not completed.</returns>
    public async Task<GuidedResult<MetricCheck>> CheckMetricAsync(SessionId sessionId, string grain, string expression, CancellationToken cancellationToken)
    {
        var (outcome, context) = await LoadAsync(sessionId, cancellationToken);
        if (context is null)
        {
            return GuidedResult.Failure<MetricCheck>(outcome);
        }

        if (!context.State.IsCompleted(GuidedStepKind.DefineRelationships))
        {
            return GuidedResult.Failure<MetricCheck>(GuidedOutcome.StepNotAvailable);
        }

        return GuidedResult.Success(await MetricEvaluator.EvaluateAsync(access, context.Workspace.DatabasePath, context.Schema.Schema, context.State, grain, expression, cancellationToken));
    }

    /// <summary>Computes a definition on the session database; an error result when it cannot be computed.</summary>
    private async Task<(MetricValue? Metric, GuidedResult<StepItemView>? Error)> ComputeAsync(SessionId sessionId, MetricValue metric, CancellationToken cancellationToken)
    {
        var check = await CheckMetricAsync(sessionId, metric.Grain, metric.Expression, cancellationToken);
        if (check.Value is null)
        {
            return (null, GuidedResult.Failure<StepItemView>(check.Outcome));
        }

        return check.Value.Error is { } error
            ? (null, GuidedResult.Failure<StepItemView>(GuidedOutcome.InvalidAnswer, error))
            : (metric with { Result = check.Value.Value }, null);
    }

    /// <summary>Shows the suggestion without an answer: the item is marked skipped and the suggestion is applied.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="step">The step.</param>
    /// <param name="targetId">The item.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The item view with its suggestion and notes, or a failure.</returns>
    public Task<GuidedResult<StepItemView>> RevealAsync(SessionId sessionId, GuidedStepKind step, string targetId, CancellationToken cancellationToken) =>
        MutateItemAsync(sessionId, step, targetId, (context, item) =>
        {
            if (context.State.Find(step, targetId) is not null)
            {
                return (null, null);
            }

            return (SkippedDecision(context, step, item), null);
        }, cancellationToken);

    /// <summary>Completes the current step when every item is answered or skipped.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="step">The step.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The completed step's view, or a failure.</returns>
    public async Task<GuidedResult<StepView>> CompleteAsync(SessionId sessionId, GuidedStepKind step, CancellationToken cancellationToken)
    {
        using var gate = await locks.AcquireAsync(sessionId, cancellationToken);
        var (outcome, context) = await LoadAsync(sessionId, cancellationToken);
        if (context is null)
        {
            return GuidedResult.Failure<StepView>(outcome);
        }

        var stepOutcome = CheckCurrent(context.State, step);
        if (stepOutcome != GuidedOutcome.Ok)
        {
            return GuidedResult.Failure<StepView>(stepOutcome);
        }

        var remaining = GuidedItemCatalog.ItemsFor(step, context.Schema.Schema, context.State)
            .Count(item => context.State.Find(step, item.TargetId) is null);
        if (remaining > 0)
        {
            return GuidedResult.Failure<StepView>(GuidedOutcome.StepIncomplete, $"{remaining} item(s) still need an answer.");
        }

        var completed = context with { State = context.State.CompleteCurrentStep() };
        await SaveAsync(completed, cancellationToken);
        if (step == GuidedStepKind.DefineRelationships)
        {
            access.Scheduler.TrySchedule(sessionId);
            completed = await WithMetricValuesAsync(completed, cancellationToken);
        }

        return GuidedResult.Success(_views.BuildStep(completed, step));
    }

    /// <summary>Returns the overview used to resume a session (starting the guided flow once the pipeline completed).</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The overview, or a failure.</returns>
    public async Task<GuidedResult<SessionOverview>> GetOverviewAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        var workspace = await store.FindAsync(sessionId, cancellationToken);
        if (workspace is null)
        {
            return GuidedResult.Failure<SessionOverview>(GuidedOutcome.SessionNotFound);
        }

        var hasWalkthrough = workspace.SampleId is not null && walkthroughs.Find(workspace.SampleId) is not null;
        GuidedSessionState? state = null;
        if (workspace.Status == SessionStatus.Completed)
        {
            state = await store.ReadArtifactAsync<GuidedSessionState>(sessionId, SessionArtifact.Guided, cancellationToken) ?? GuidedSessionState.Start();
        }

        var steps = Enum.GetValues<GuidedStepKind>()
            .Select(step => new StepSummary(step, state is null ? StepStatus.Locked : StepViewBuilder.StatusOf(state, step)))
            .ToList();
        return GuidedResult.Success(new SessionOverview(sessionId.Value, workspace.SampleId, workspace.Status, hasWalkthrough, state?.CurrentStep, steps));
    }

    private async Task<GuidedResult<StepItemView>> MutateItemAsync(
        SessionId sessionId,
        GuidedStepKind step,
        string targetId,
        Func<GuidedContext, GuidedItem, (Decision? Decision, string? Error)> decide,
        CancellationToken cancellationToken)
    {
        using var gate = await locks.AcquireAsync(sessionId, cancellationToken);
        var (outcome, context) = await LoadAsync(sessionId, cancellationToken);
        if (context is null)
        {
            return GuidedResult.Failure<StepItemView>(outcome);
        }

        var stepOutcome = CheckEditable(context.State, step);
        if (stepOutcome != GuidedOutcome.Ok)
        {
            return GuidedResult.Failure<StepItemView>(stepOutcome);
        }

        var item = GuidedItemCatalog.ItemsFor(step, context.Schema.Schema, context.State)
            .FirstOrDefault(candidate => string.Equals(candidate.TargetId, targetId, StringComparison.Ordinal));
        if (item is null)
        {
            return GuidedResult.Failure<StepItemView>(GuidedOutcome.ItemNotFound);
        }

        var (decision, error) = decide(context, item);
        if (error is not null)
        {
            return GuidedResult.Failure<StepItemView>(GuidedOutcome.InvalidAnswer, error);
        }

        IReadOnlyList<ImpactMark>? impact = null;
        if (decision is not null)
        {
            (context, impact) = await ApplyAsync(context, decision, cancellationToken);
        }

        return GuidedResult.Success(_views.BuildItem(context, step, item) with { Impact = impact });
    }

    /// <summary>
    /// Stores a decision. In a completed step the change also reaches later steps: items that disappear lose their
    /// decision, new items wait for an answer, dependent decisions are marked, metric values are computed again and the
    /// knowledge graph is rebuilt.
    /// </summary>
    private async Task<(GuidedContext Context, IReadOnlyList<ImpactMark>? Impact)> ApplyAsync(GuidedContext context, Decision decision, CancellationToken cancellationToken)
    {
        if (!context.State.IsCompleted(decision.Step))
        {
            context = context with { State = context.State.WithDecision(decision).WithoutMark(decision.Step, decision.TargetId) };
            await SaveAsync(context, cancellationToken);
            return (context, null);
        }

        var (state, impact) = DecisionImpact.Apply(context.Schema.Schema, context.State, decision);
        context = context with { State = await WithMetricResultsAsync(context, state, cancellationToken), MetricValues = null };
        await store.WriteArtifactAsync(context.Workspace.Id, SessionArtifact.MetricValues, new Dictionary<string, MetricCheck>(StringComparer.Ordinal), cancellationToken);
        await SaveAsync(context, cancellationToken);
        if (context.State.IsCompleted(GuidedStepKind.DefineRelationships))
        {
            access.Scheduler.TrySchedule(context.Workspace.Id);
            context = await WithMetricValuesAsync(context, cancellationToken);
        }

        return (context, impact);
    }

    /// <summary>Computes the value of every certified metric again with the new decisions (joins follow the roles).</summary>
    private async Task<GuidedSessionState> WithMetricResultsAsync(GuidedContext context, GuidedSessionState state, CancellationToken cancellationToken)
    {
        if (!state.IsCompleted(GuidedStepKind.DefineRelationships))
        {
            return state;
        }

        foreach (var decision in state.Decisions.Where(decision => decision.Value.Metric is not null).ToList())
        {
            var metric = decision.Value.Metric!;
            var check = await MetricEvaluator.EvaluateAsync(access, context.Workspace.DatabasePath, context.Schema.Schema, state, metric.Grain, metric.Expression, cancellationToken);
            state = state.WithDecision(decision with { Value = decision.Value with { Metric = metric with { Result = check.Value } } });
        }

        return state;
    }

    /// <summary>Removes the mark on an item: the user looked at it and keeps the decision.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="step">The step.</param>
    /// <param name="targetId">The item.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The item, or a failure.</returns>
    public async Task<GuidedResult<StepItemView>> DismissMarkAsync(SessionId sessionId, GuidedStepKind step, string targetId, CancellationToken cancellationToken)
    {
        using var gate = await locks.AcquireAsync(sessionId, cancellationToken);
        var (outcome, context) = await LoadAsync(sessionId, cancellationToken);
        if (context is null)
        {
            return GuidedResult.Failure<StepItemView>(outcome);
        }

        var item = GuidedItemCatalog.ItemsFor(step, context.Schema.Schema, context.State).FirstOrDefault(candidate => candidate.TargetId == targetId);
        if (item is null)
        {
            return GuidedResult.Failure<StepItemView>(GuidedOutcome.ItemNotFound);
        }

        context = context with { State = context.State.WithoutMark(step, targetId) };
        await store.WriteArtifactAsync(sessionId, SessionArtifact.Guided, context.State, cancellationToken);
        return GuidedResult.Success(_views.BuildItem(context, step, item));
    }

    /// <summary>
    /// Auto mode: answers every remaining item of the available steps and completes each step. In Explore (the sample
    /// has a walkthrough) an item gets the walkthrough's answer, so the ontology is the one the ready-made answers and
    /// traces were prepared with; elsewhere, and for items the walkthrough does not cover, it gets the suggestion the
    /// policy applies (as if "show suggestion" were used).
    /// </summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The overview after Auto mode, or a failure.</returns>
    public async Task<GuidedResult<SessionOverview>> AutoAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        using (await locks.AcquireAsync(sessionId, cancellationToken))
        {
            var (outcome, loaded) = await LoadAsync(sessionId, cancellationToken);
            if (loaded is null)
            {
                return GuidedResult.Failure<SessionOverview>(outcome);
            }

            var context = loaded;
            var relationshipsDone = context.State.IsCompleted(GuidedStepKind.DefineRelationships);
            while (GuidedSessionState.DecisionSteps.Contains(context.State.CurrentStep))
            {
                var step = context.State.CurrentStep;
                if (step == GuidedStepKind.DefineMetrics)
                {
                    context = await WithMetricValuesAsync(context, cancellationToken);
                }

                foreach (var item in GuidedItemCatalog.ItemsFor(step, context.Schema.Schema, context.State).Where(item => context.State.Find(step, item.TargetId) is null))
                {
                    context = context with { State = context.State.WithDecision(AutoDecision(context, step, item)) };
                }

                context = context with { State = context.State.CompleteCurrentStep() };
            }

            await SaveAsync(context, cancellationToken);
            if (!relationshipsDone && context.State.IsCompleted(GuidedStepKind.DefineRelationships))
            {
                access.Scheduler.TrySchedule(sessionId);
            }
        }

        return await GetOverviewAsync(sessionId, cancellationToken);
    }

    /// <summary>Rebuilds the ontology artifacts from the current schema, suggestions and decisions.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the ontology is stored.</returns>
    public async Task RebuildAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        using (await locks.AcquireAsync(sessionId, cancellationToken))
        {
            var (_, context) = await LoadAsync(sessionId, cancellationToken);
            if (context is not null)
            {
                await SaveAsync(context, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Auto mode's answer: in Explore the walkthrough's, so Auto mode builds the ontology the ready-made answers were
    /// prepared with; otherwise (and for items the walkthrough does not cover) the suggestion, as a skip applies it.
    /// </summary>
    private Decision AutoDecision(GuidedContext context, GuidedStepKind step, GuidedItem item)
    {
        if (context.Walkthrough?.Find(step, item.TargetId)?.Expected is not { } expected)
        {
            return SkippedDecision(context, step, item);
        }

        var value = context.WithMetricValue(expected);
        var provenance = new Provenance(ProvenanceKind.UserAccepted, null, [new Evidence("walkthrough", "Answered as the walkthrough expects.")], WalkthroughRationale);
        return new Decision(step, item.TargetId, value, value, true, provenance);
    }

    private Decision SkippedDecision(GuidedContext context, GuidedStepKind step, GuidedItem item)
    {
        var applied = suggestions.Suggest(step, item, context.Schema.Schema, context.State, context.Llm);
        var rationale = applied.AppliedSource == SuggestionSource.Llm
            ? "AI suggestion applied without user review."
            : "Rule suggestion applied without user review.";
        var provenance = applied.Applied.Provenance with { Rationale = rationale };
        var value = context.WithMetricValue(applied.Applied.ProposedValue);
        return new Decision(step, item.TargetId, value, value, true, provenance);
    }

    /// <summary>Decisions can be made in the current step and changed in completed steps 1–4.</summary>
    private static GuidedOutcome CheckEditable(GuidedSessionState state, GuidedStepKind step) =>
        state.IsCompleted(step) && GuidedSessionState.DecisionSteps.Contains(step) ? GuidedOutcome.Ok : CheckCurrent(state, step);

    private static GuidedOutcome CheckCurrent(GuidedSessionState state, GuidedStepKind step) => StepViewBuilder.StatusOf(state, step) switch
    {
        StepStatus.Current => GuidedOutcome.Ok,
        StepStatus.Completed => GuidedOutcome.StepReadOnly,
        _ => GuidedOutcome.StepNotAvailable,
    };

    private async Task<(GuidedOutcome Outcome, GuidedContext? Context)> LoadAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        var workspace = await store.FindAsync(sessionId, cancellationToken);
        if (workspace is null)
        {
            return (GuidedOutcome.SessionNotFound, null);
        }

        var schema = workspace.Status == SessionStatus.Completed
            ? await store.ReadArtifactAsync<SessionSchema>(sessionId, SessionArtifact.Schema, cancellationToken)
            : null;
        if (schema is null)
        {
            return (GuidedOutcome.NotReady, null);
        }

        var state = await store.ReadArtifactAsync<GuidedSessionState>(sessionId, SessionArtifact.Guided, cancellationToken) ?? GuidedSessionState.Start();
        var walkthrough = workspace.SampleId is null ? null : walkthroughs.Find(workspace.SampleId);
        var llm = await store.ReadArtifactAsync<LlmSuggestionSet>(sessionId, SessionArtifact.Suggestions, cancellationToken);
        var context = new GuidedContext(workspace, schema, state, walkthrough, llm);
        return (GuidedOutcome.Ok, state.IsCompleted(GuidedStepKind.DefineRelationships) ? await WithMetricValuesAsync(context, cancellationToken) : context);
    }

    /// <summary>
    /// Loads the cached values of the step 4 definitions (rule proposals, walkthrough answers and alternatives) and
    /// computes the missing ones through the SQL guard.
    /// </summary>
    private async Task<GuidedContext> WithMetricValuesAsync(GuidedContext context, CancellationToken cancellationToken)
    {
        var sessionId = context.Workspace.Id;
        var values = await store.ReadArtifactAsync<Dictionary<string, MetricCheck>>(sessionId, SessionArtifact.MetricValues, cancellationToken)
            ?? new Dictionary<string, MetricCheck>(StringComparer.Ordinal);
        var walkthroughStep = context.Walkthrough?.StepOf(GuidedStepKind.DefineMetrics);
        var definitions = MetricRules.Candidates(context.Schema.Schema, context.State).Select(candidate => candidate.Proposal)
            .Concat((walkthroughStep?.Items ?? []).SelectMany(item => (item.Alternatives ?? []).Prepend(item.Expected)).Select(value => value.Metric).OfType<MetricValue>());
        var changed = false;
        foreach (var definition in definitions.Where(definition => !values.ContainsKey(MetricEvaluator.Key(definition.Grain, definition.Expression))))
        {
            values[MetricEvaluator.Key(definition.Grain, definition.Expression)] = await MetricEvaluator.EvaluateAsync(
                access, context.Workspace.DatabasePath, context.Schema.Schema, context.State, definition.Grain, definition.Expression, cancellationToken);
            changed = true;
        }

        if (changed)
        {
            await store.WriteArtifactAsync(sessionId, SessionArtifact.MetricValues, values, cancellationToken);
        }

        return context with { MetricValues = values };
    }

    private async Task SaveAsync(GuidedContext context, CancellationToken cancellationToken)
    {
        var sessionId = context.Workspace.Id;
        var members = await EnumerationMemberReader.ReadAsync(access.Guard, context.Workspace.DatabasePath, context.Schema.Schema, context.State, access.GuardSettings.Timeout, cancellationToken);
        var ontology = OntologyBuilder.Build(context.Schema.Schema, context.State, settings.NamespaceFor(context.Workspace.SampleId ?? sessionId.Value), members);
        await store.WriteArtifactAsync(sessionId, SessionArtifact.Guided, context.State, cancellationToken);
        await store.WriteArtifactAsync(sessionId, SessionArtifact.Ontology, ontology, cancellationToken);
        await store.WriteTextArtifactAsync(sessionId, SessionArtifact.OntologyTurtle, projector.ToTurtle(ontology), cancellationToken);
    }
}
