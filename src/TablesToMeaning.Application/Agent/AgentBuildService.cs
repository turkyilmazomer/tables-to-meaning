using TablesToMeaning.Application.Errors;
using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Domain.Guided;

namespace TablesToMeaning.Application.Agent;

/// <summary>
/// The MCP build tools without the transport: with a connection code that allows building, the user's assistant goes
/// through steps 1 to 4 like the user would. It reads a step with the database's facts and the rules' suggestions,
/// records decisions (validated by the same rules as the user's answers, recorded as the assistant's and never scored),
/// checks metric definitions and completes steps. The app shows every change live. Nothing here calls a model.
/// </summary>
public sealed class AgentBuildService(AgentRuntime runtime, AgentData data, GuidedSessionService guided)
{
    private const string NextAfterStatus = "Call get_step with the current step.";
    private const string NextAfterAll = "Steps 1 to 4 are completed. Call get_ontology, find_paths and run_query to answer questions with the ontology.";
    private const string NextWhileReading = "The database is still being read. Call get_build_status again in a few seconds.";
    private const string NextWhenDecided = "Every item has a decision. Call complete_step for this step.";
    private const string NextToDecide = "Call submit_decision for each item without a decision (use its id), then complete_step.";
    private const string NextAfterStepThree = " The knowledge graph is being built; get_ontology, find_paths and run_query work now.";

    private static readonly Dictionary<GuidedStepKind, string> Tasks = new()
    {
        [GuidedStepKind.ClassifyTables] = "Say what each table is: concept (a business thing with its own attributes, becomes an OWL class), linkTable (a primary key of exactly two foreign keys and nothing else, becomes a many-to-many relationship) or valueList (a short, stable list of allowed values, becomes a SKOS concept scheme). Decide from the facts; the suggestion is the rules' guess.",
        [GuidedStepKind.NameConcepts] = "Give each concept the name a business user would say, in the singular (for example Invoice Line, Flight Leg), a one-sentence description, and the other words people use for it (synonyms). The agent that answers questions later matches words against exactly these names.",
        [GuidedStepKind.DefineRelationships] = "Name each relationship as a verb phrase read from its source (for example placedBy, reportsTo), keep or reverse its direction, and mark functional when each source has at most one target. For a self-reference such as a manager column, set inferChain to add a separate transitive chain property; inverse names the reverse direction.",
        [GuidedStepKind.DefineMetrics] = "Certify each metric: the grain (the table whose rows it counts once each), an aggregate SQL expression with Table.Column references (no joins: the server adds them), a format and a label. Call check_metric to see the value before you submit.",
    };

    private readonly AgentContexts contexts = runtime.Contexts;
    private readonly AgentRateLimiter limiter = runtime.Limiter;
    private readonly AgentActivityFeed feed = runtime.Feed;

    /// <summary>Where the build is: the six steps and the one to work on.</summary>
    /// <param name="contextId">The context.</param>
    /// <param name="caller">Who calls.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The status.</returns>
    public async Task<AgentBuildStatus> GetStatusAsync(string contextId, AgentCaller caller, CancellationToken cancellationToken)
    {
        var sessionId = await EnterAsync(contextId, caller, cancellationToken);
        var overview = Value(await guided.GetOverviewAsync(sessionId, cancellationToken));
        var steps = overview.Steps.Select(step => new AgentBuildStep(AgentDecisionMapper.StepName(step.Step), AgentDecisionMapper.Camel(step.Status))).ToList();
        if (overview.CurrentStep is not { } current)
        {
            return new AgentBuildStatus(steps, null, NextWhileReading);
        }

        return AgentDecisionMapper.BuildSteps.Contains(current)
            ? new AgentBuildStatus(steps, AgentDecisionMapper.StepName(current), NextAfterStatus)
            : new AgentBuildStatus(steps, null, NextAfterAll);
    }

    /// <summary>A step's items with the database's facts and the rules' suggestion for each.</summary>
    /// <param name="contextId">The context.</param>
    /// <param name="step">The step.</param>
    /// <param name="caller">Who calls.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The step.</returns>
    public async Task<AgentBuildStepView> GetStepAsync(string contextId, GuidedStepKind step, AgentCaller caller, CancellationToken cancellationToken)
    {
        RequireBuildStep(step);
        var sessionId = await EnterAsync(contextId, caller, cancellationToken);
        var result = Value(await guided.GetStepSuggestionsAsync(sessionId, step, cancellationToken));
        var items = result.View.Items.Select(item => AgentBuildViews.Item(item, result.Rules[item.TargetId])).ToList();
        var remaining = items.Count(item => !item.Decided);
        var status = AgentDecisionMapper.Camel(result.View.Status);
        var next = remaining == 0 ? NextWhenDecided : NextToDecide;
        if (result.View.Status == StepStatus.Completed)
        {
            next = "This step is completed. Call get_build_status.";
        }

        return new AgentBuildStepView(AgentDecisionMapper.StepName(step), status, Tasks[step], items, remaining, next);
    }

    /// <summary>Records the assistant's decision for an item.</summary>
    /// <param name="contextId">The context.</param>
    /// <param name="step">The step.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="decision">The decision.</param>
    /// <param name="caller">Who calls.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The recorded decision.</returns>
    public async Task<AgentDecisionResult> SubmitAsync(string contextId, GuidedStepKind step, string itemId, AgentDecision? decision, AgentCaller caller, CancellationToken cancellationToken)
    {
        RequireBuildStep(step);
        var answer = AgentDecisionMapper.FromAgent(step, decision);
        var sessionId = await EnterAsync(contextId, caller, cancellationToken);
        var target = (itemId ?? string.Empty).Trim();
        var item = Value(await guided.SubmitAsync(sessionId, step, target, answer, cancellationToken, DecisionActor.Assistant));
        feed.Publish(AgentActivityFeed.SessionKey(sessionId), new AgentDecisionActivity(AgentDecisionMapper.StepName(step), item.TargetId));
        var view = Value(await guided.GetStepAsync(sessionId, step, cancellationToken));
        var remaining = view.Items.Count(candidate => candidate.Status == ItemStatus.Pending);
        var recorded = item.Answer is null ? new AgentDecision() : AgentDecisionMapper.ToAgent(item.Answer);
        return new AgentDecisionResult(AgentDecisionMapper.StepName(step), item.TargetId, recorded, item.Reveal?.SuggestionMatch.IsMatch ?? false, remaining, remaining == 0 ? NextWhenDecided : NextToDecide);
    }

    /// <summary>Computes a metric definition on the database without saving it.</summary>
    /// <param name="contextId">The context.</param>
    /// <param name="grain">The grain table.</param>
    /// <param name="expression">The aggregate expression.</param>
    /// <param name="caller">Who calls.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The value and query, or why there is none.</returns>
    public async Task<AgentMetricCheck> CheckMetricAsync(string contextId, string grain, string expression, AgentCaller caller, CancellationToken cancellationToken)
    {
        var sessionId = await EnterAsync(contextId, caller, cancellationToken);
        var check = Value(await guided.CheckMetricAsync(sessionId, (grain ?? string.Empty).Trim(), (expression ?? string.Empty).Trim(), cancellationToken));
        return new AgentMetricCheck(check.Value, check.Sql, check.Error);
    }

    /// <summary>Completes a step once every item has a decision.</summary>
    /// <param name="contextId">The context.</param>
    /// <param name="step">The step.</param>
    /// <param name="caller">Who calls.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The completed step and the one to work on now.</returns>
    public async Task<AgentStepCompleted> CompleteStepAsync(string contextId, GuidedStepKind step, AgentCaller caller, CancellationToken cancellationToken)
    {
        RequireBuildStep(step);
        var sessionId = await EnterAsync(contextId, caller, cancellationToken);
        Value(await guided.CompleteAsync(sessionId, step, cancellationToken));
        feed.Publish(AgentActivityFeed.SessionKey(sessionId), new AgentDecisionActivity(AgentDecisionMapper.StepName(step), null));
        var overview = Value(await guided.GetOverviewAsync(sessionId, cancellationToken));
        var current = overview.CurrentStep is { } next && AgentDecisionMapper.BuildSteps.Contains(next) ? next : (GuidedStepKind?)null;
        var hint = current is { } open ? $"Call get_step with {AgentDecisionMapper.StepName(open)}." : NextAfterAll;
        if (step == GuidedStepKind.DefineRelationships)
        {
            hint += NextAfterStepThree;
        }

        return new AgentStepCompleted(AgentDecisionMapper.StepName(step), current is { } now ? AgentDecisionMapper.StepName(now) : null, hint);
    }

    private static void RequireBuildStep(GuidedStepKind step)
    {
        if (!AgentDecisionMapper.BuildSteps.Contains(step))
        {
            throw new AgentToolException(UserError.Of("agent.notBuildStep"));
        }
    }

    /// <summary>Checks the context and its code (it must allow building and still be valid) and counts the call.</summary>
    private async Task<SessionId> EnterAsync(string contextId, AgentCaller caller, CancellationToken cancellationToken)
    {
        if (!runtime.Settings.Enabled)
        {
            throw new AgentToolException(UserError.Of("agent.disabled"));
        }

        var context = contexts.Get(contextId);
        if (context is not { Kind: AgentContextKind.Session, CanBuild: true, SessionId: { } sessionId })
        {
            throw new AgentToolException(UserError.Of("agent.readOnlyCode"));
        }

        limiter.Acquire(AgentAction.Build, caller, context.Id);
        if (!await data.Codes.HasCodeAsync(sessionId, cancellationToken))
        {
            contexts.CloseSession(sessionId);
            throw new AgentToolException(UserError.Of("agent.codeInvalid"));
        }

        return sessionId;
    }

    /// <summary>The value of a guided result, or a tool error the assistant can read.</summary>
    private static T Value<T>(GuidedResult<T> result)
        where T : class =>
        result.Value ?? throw new AgentToolException(Error(result));

    private static UserError Error<T>(GuidedResult<T> result)
        where T : class
    {
        if (result.Error is { } error)
        {
            return error;
        }

        if (result.Message is { Length: > 0 } message)
        {
            return UserError.Of("agent.invalidDecision", ("reason", message));
        }

        return result.Outcome switch
        {
            GuidedOutcome.SessionNotFound => UserError.Of("agent.codeInvalid"),
            GuidedOutcome.NotReady => UserError.Of("agent.notReady"),
            GuidedOutcome.QuotaExceeded => UserError.Of("quota.exceeded"),
            _ => UserError.Of("outcome." + AgentDecisionMapper.Camel(result.Outcome)),
        };
    }
}
