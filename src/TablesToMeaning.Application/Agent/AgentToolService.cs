using System.Globalization;
using TablesToMeaning.Application.Errors;
using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Querying;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Domain.Querying;

namespace TablesToMeaning.Application.Agent;

/// <summary>
/// The MCP tools without the transport: open a sample (no code) or a session (connection code), read the ontology,
/// plan paths, read values and run one SELECT through the SQL guard. Every query becomes an answer the app shows live:
/// in the session's step 5, or on the watch page of a sample context. Nothing here calls a model.
/// </summary>
public sealed class AgentToolService(AgentRuntime runtime, AgentData data, QuerySessions sessions, QuestionAnsweringService answering, SessionLocks locks, TimeProvider time)
{
    /// <summary>The sample ids <c>open_sample</c> accepts.</summary>
    public static readonly IReadOnlyList<string> SampleIds = ["chinook", "northwind", "aero"];

    private const string NextAfterOpen = "Call get_ontology with this context next. Then find_paths, then run_query.";
    private const string SessionNote = "The user sees your queries live in the app, in step 5, marked \"asked by your assistant\".";
    private const string BuildNote = "This code also lets you build the ontology: the user sees every decision live in the app.";
    private const string NextAfterBuildOpen = "Call get_build_status to see the steps; build with get_step, submit_decision and complete_step. Once steps 1 to 3 are completed, get_ontology, find_paths and run_query work too.";
    private const int MaxContextAnswers = 50;
    private const int MaxEchoLength = 80;
    private const int MaxExtraAttempts = 4;

    private readonly AgentSettings settings = runtime.Settings;
    private readonly AgentContexts contexts = runtime.Contexts;
    private readonly AgentRateLimiter limiter = runtime.Limiter;
    private readonly AgentActivityFeed feed = runtime.Feed;
    private readonly Usage.UsageCounter usage = runtime.Usage;
    private readonly IAgentSampleWorlds samples = data.Samples;
    private readonly IAgentConnectionStore codes = data.Codes;
    private readonly ISampleCatalog catalog = data.Catalog;

    /// <summary>Opens a bundled sample with its walkthrough ontology.</summary>
    /// <param name="sampleId">chinook, northwind or aero.</param>
    /// <param name="caller">Who calls.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The context.</returns>
    public async Task<AgentOpenResult> OpenSampleAsync(string sampleId, AgentCaller caller, CancellationToken cancellationToken)
    {
        EnsureEnabled();
        var id = (sampleId ?? string.Empty).Trim().ToLowerInvariant();
        if (!SampleIds.Contains(id, StringComparer.Ordinal) || catalog.Find(id) is null)
        {
            throw new AgentToolException(UserError.Of("agent.unknownSample", ("sample", Shorten(sampleId ?? string.Empty, MaxEchoLength))));
        }

        limiter.Acquire(AgentAction.Open, caller, null);
        var world = await samples.GetAsync(id, cancellationToken) ?? throw new AgentToolException(UserError.Of("agent.sampleUnavailable", ("sample", id)));
        var context = contexts.Open(AgentContextKind.Sample, id, null);
        usage.Add(Usage.UsageCounter.AgentSample(id));
        usage.Add(Usage.UsageCounter.AgentClient(caller.Client));
        var watchUrl = $"{BaseUrl(caller)}/watch/{context.WatchId}";
        return Opened(context, world, watchUrl, null);
    }

    /// <summary>Opens a user's session through a connection code.</summary>
    /// <param name="connectionCode">The code from the app.</param>
    /// <param name="caller">Who calls.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The context.</returns>
    public async Task<AgentOpenResult> OpenSessionAsync(string connectionCode, AgentCaller caller, CancellationToken cancellationToken)
    {
        EnsureEnabled();
        limiter.Acquire(AgentAction.Open, caller, null);
        var code = (connectionCode ?? string.Empty).Trim();
        var connection = code.Length is > 0 and <= 64 ? await codes.ResolveAsync(code, cancellationToken) : null;
        if (connection is null)
        {
            throw new AgentToolException(UserError.Of("agent.codeInvalid"));
        }

        // A code that allows building opens the session before its ontology has relationships: building is what comes next.
        var world = connection.CanBuild ? await TrySessionWorldAsync(connection.SessionId, cancellationToken) : await SessionWorldAsync(connection.SessionId, cancellationToken);
        var context = contexts.Open(AgentContextKind.Session, null, connection.SessionId, connection.CanBuild);
        usage.Add(Usage.UsageCounter.AgentSession);
        usage.Add(Usage.UsageCounter.AgentClient(caller.Client));
        if (!connection.CanBuild)
        {
            return Opened(context, world!, null, SessionNote);
        }

        return world is null
            ? new AgentOpenResult(context.Id, "Your session", "A database whose ontology is still to be built in steps 1 to 4.", 0, 0, 0, null, BuildNote, NextAfterBuildOpen)
            : Opened(context, world, null, BuildNote) with { Next = NextAfterBuildOpen };
    }

    /// <summary>Reads the ontology of a context.</summary>
    /// <param name="contextId">The context.</param>
    /// <param name="caller">Who calls.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Concepts, relationships, metrics and notes.</returns>
    public async Task<AgentOntology> GetOntologyAsync(string contextId, AgentCaller caller, CancellationToken cancellationToken)
    {
        var (_, world) = await EnterAsync(contextId, AgentAction.Call, caller, cancellationToken);
        return AgentOntologyView.Ontology(world.World);
    }

    /// <summary>Plans the shortest paths from one concept to others.</summary>
    /// <param name="contextId">The context.</param>
    /// <param name="from">The start concept (for a metric: its grain's concept).</param>
    /// <param name="to">The other concepts.</param>
    /// <param name="caller">Who calls.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The paths with their joins.</returns>
    public async Task<AgentPaths> FindPathsAsync(string contextId, string from, IReadOnlyList<string> to, AgentCaller caller, CancellationToken cancellationToken)
    {
        var (_, world) = await EnterAsync(contextId, AgentAction.Call, caller, cancellationToken);
        var targets = to ?? [];
        if (targets.Count > settings.MaxPathTargets)
        {
            throw new AgentToolException(UserError.Of("agent.tooMany", ("field", "to"), ("limit", Number(settings.MaxPathTargets))));
        }

        return AgentOntologyView.Paths(world.World, from ?? string.Empty, targets);
    }

    /// <summary>Reads the values of a list of values, or the most frequent values of an attribute.</summary>
    /// <param name="contextId">The context.</param>
    /// <param name="element">A value list's concept id or an attribute id.</param>
    /// <param name="caller">Who calls.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The values.</returns>
    public async Task<AgentValues> GetValuesAsync(string contextId, string element, AgentCaller caller, CancellationToken cancellationToken)
    {
        var (_, world) = await EnterAsync(contextId, AgentAction.Call, caller, cancellationToken);
        var id = element ?? string.Empty;
        return ListValues(world.World, id) ?? AttributeValues(world, id) ?? throw new AgentToolException(UserError.Of("agent.unknownElement", ("id", Shorten(id, MaxEchoLength))));
    }

    /// <summary>The members of a list of values; a concept that is not one is refused with a hint.</summary>
    private AgentValues? ListValues(QueryWorld world, string id)
    {
        if (world.Class(id) is not { } ontClass)
        {
            return null;
        }

        return world.Members.TryGetValue(ontClass.SourceTable, out var members)
            ? new AgentValues(ontClass.Id, "valueList", [.. members.Take(settings.MaxValues).Select(member => Shorten(member.Label, settings.MaxCellLength))])
            : throw new AgentToolException(UserError.Of("agent.notValueList", ("id", ontClass.Id)));
    }

    /// <summary>The most frequent values of an attribute, from the column profile.</summary>
    private AgentValues? AttributeValues(AgentWorld world, string id)
    {
        if (world.World.Ontology.DataProperties.FirstOrDefault(property => property.Id == id) is not { } attribute)
        {
            return null;
        }

        var profile = world.Profiles.FirstOrDefault(table => table.Table.Equals(attribute.SourceTable, StringComparison.OrdinalIgnoreCase))?
            .Columns.FirstOrDefault(column => column.Column.Equals(attribute.SourceColumn, StringComparison.OrdinalIgnoreCase));
        return new AgentValues(attribute.Id, "frequentValues", [.. (profile?.TopValues ?? []).Take(settings.MaxValues).Select(value => Shorten(value, settings.MaxCellLength))]);
    }

    /// <summary>Runs one SELECT through the guard and records it as an answer the app shows.</summary>
    /// <param name="contextId">The context.</param>
    /// <param name="question">The user's question, as asked.</param>
    /// <param name="sql">One SELECT; metric placeholders are expanded.</param>
    /// <param name="concepts">The ontology elements the query relies on (for the trace and the graph).</param>
    /// <param name="caller">Who calls.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The rows, or why the query did not run.</returns>
    public async Task<AgentQueryResult> RunQueryAsync(string contextId, string question, string sql, IReadOnlyList<string>? concepts, AgentCaller caller, CancellationToken cancellationToken)
    {
        var text = Require(question, "question", settings.MaxQuestionLength);
        var template = Require(sql, "sql", settings.MaxSqlLength);
        var ids = concepts ?? [];
        if (ids.Count > settings.MaxConcepts)
        {
            throw new AgentToolException(UserError.Of("agent.tooMany", ("field", "concepts"), ("limit", Number(settings.MaxConcepts))));
        }

        var (context, world) = await EnterAsync(contextId, AgentAction.Query, caller, cancellationToken);
        var query = world.World;
        var links = ids.Distinct(StringComparer.Ordinal).Select(id => query.Elements.TryGetValue(id, out var element) ? new ConceptLink(element.Label, element.Id, element.Kind, element.Label) : null).OfType<ConceptLink>().ToList();
        var unknown = ids.Where(id => !query.Elements.ContainsKey(id)).Distinct(StringComparer.Ordinal).Select(id => Shorten(id, MaxEchoLength)).ToList();
        var (expanded, metricIds, rows, problem, error) = await answering.RunCodedAsync(query, template, query.MacroMetrics, cancellationToken);
        usage.Add(rows is null ? Usage.UsageCounter.AgentQueryFailed : Usage.UsageCounter.AgentQueryRan);
        await RecordAsync(context, query, new AgentRun(text, links, new QueryAttempt(template, expanded, problem, error), metricIds, rows), cancellationToken);
        return rows is null
            ? new AgentQueryResult(false, [], [], 0, false, expanded, new AgentError(error?.Code ?? "guard.invalid", problem ?? "The query did not run."), unknown)
            : new AgentQueryResult(true, rows.Columns, [.. rows.Rows.Take(settings.MaxRows).Select(row => (IReadOnlyList<object?>)[.. row.Select(Cell)])], rows.Rows.Count, rows.Truncated || rows.Rows.Count > settings.MaxRows, expanded, null, unknown);
    }

    /// <summary>The answers of a watch page and the sample it shows.</summary>
    /// <param name="watchId">The watch id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The context, its world and answers, or null.</returns>
    public async Task<(AgentContext Context, AgentWorld World)?> WatchAsync(string watchId, CancellationToken cancellationToken)
    {
        if (contexts.FindByWatch(watchId) is not { SampleId: { } sampleId } context || await samples.GetAsync(sampleId, cancellationToken) is not { } world)
        {
            return null;
        }

        return (context, world);
    }

    private static AgentOpenResult Opened(AgentContext context, AgentWorld world, string? watchUrl, string? appNote) => new(
        context.Id,
        world.Title,
        world.Description,
        world.World.Ontology.Classes.Count,
        world.World.Ontology.ObjectProperties.Count(property => property.Source != Domain.Ontology.ObjectPropertySource.Chain),
        world.World.Ontology.Metrics.Count,
        watchUrl,
        appNote,
        NextAfterOpen);

    private async Task<(AgentContext Context, AgentWorld World)> EnterAsync(string contextId, AgentAction action, AgentCaller caller, CancellationToken cancellationToken)
    {
        EnsureEnabled();
        var context = contexts.Get(contextId);
        limiter.Acquire(action, caller, context.Id);
        if (context.Kind == AgentContextKind.Sample)
        {
            return (context, await samples.GetAsync(context.SampleId!, cancellationToken) ?? throw new AgentToolException(UserError.Of("agent.sampleUnavailable", ("sample", context.SampleId!))));
        }

        // A revoked code closes its contexts at once (see AgentContexts.CloseSession); this also catches a code revoked on
        // another instance or before a restart.
        if (!await codes.HasCodeAsync(context.SessionId!.Value, cancellationToken))
        {
            contexts.CloseSession(context.SessionId.Value);
            throw new AgentToolException(UserError.Of("agent.codeInvalid"));
        }

        return (context, await SessionWorldAsync(context.SessionId.Value, cancellationToken));
    }

    /// <summary>The session's world, or null while its ontology has no relationships yet (steps 1 to 3 not completed).</summary>
    private async Task<AgentWorld?> TrySessionWorldAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        try
        {
            return await SessionWorldAsync(sessionId, cancellationToken);
        }
        catch (AgentToolException exception) when (exception.Error.Code == "agent.stepsIncomplete")
        {
            return null;
        }
    }

    private async Task<AgentWorld> SessionWorldAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        var (outcome, session) = await sessions.LoadAsync(sessionId, Domain.Guided.GuidedStepKind.DefineRelationships, cancellationToken);
        if (outcome == GuidedOutcome.SessionNotFound || session is null && outcome is not (GuidedOutcome.NotReady or GuidedOutcome.StepNotAvailable))
        {
            throw new AgentToolException(UserError.Of("agent.codeInvalid"));
        }

        if (session is null)
        {
            throw new AgentToolException(UserError.Of("agent.stepsIncomplete"));
        }

        var sample = session.SampleId is null ? null : catalog.Find(session.SampleId);
        return new AgentWorld(
            session.World,
            session.Schema.Profiles,
            sample is null ? "Your database" : $"{sample.Title} (your ontology)",
            sample?.Description ?? "A database uploaded by the user, with the ontology they built in the app.");
    }

    private async Task RecordAsync(AgentContext context, QueryWorld world, AgentRun run, CancellationToken cancellationToken)
    {
        if (context.Kind == AgentContextKind.Session)
        {
            var sessionId = context.SessionId!.Value;
            using var held = await locks.AcquireAsync(sessionId, cancellationToken);
            var history = await sessions.HistoryAsync(sessionId, cancellationToken);
            var previous = history.LastOrDefault(answer => answer.Source == AnswerView.AgentSource && Same(answer.Question, run.Question));
            var answer = Build(previous, previous?.Id ?? QueryService.NextId(history), world, run);
            history.RemoveAll(existing => existing.Id == answer.Id);
            history.Add(answer);
            await sessions.SaveHistoryAsync(sessionId, history, cancellationToken);
            feed.Publish(AgentActivityFeed.SessionKey(sessionId), answer);
            return;
        }

        await context.Gate.WaitAsync(cancellationToken);
        try
        {
            var answers = context.Answers();
            var previous = answers.LastOrDefault(answer => Same(answer.Question, run.Question));
            var id = previous?.Id ?? "a" + (answers.Count + 1).ToString(CultureInfo.InvariantCulture);
            var answer = Build(previous, id, world, run);
            context.Upsert(answer, MaxContextAnswers);
            feed.Publish(AgentActivityFeed.WatchKey(context.WatchId!), answer);
        }
        finally
        {
            context.Gate.Release();
        }
    }

    /// <summary>One answer per question: a retry of the same question (a repair) adds an attempt to the same answer.</summary>
    private AnswerView Build(AnswerView? previous, string id, QueryWorld world, AgentRun run)
    {
        var attempts = (previous?.Ontology.Trace.Attempts ?? []).Append(run.Attempt).TakeLast(QuestionAnsweringService.MaxRepairRounds + MaxExtraAttempts).ToList();
        var answered = run.Rows is not null;
        var trace = new QueryTrace(run.Question, QueryCondition.Ontology, run.Links, [], Paths(world, run), attempts, run.Attempt.SqlTemplate, run.Attempt.Sql, answered ? run.MetricIds : [], null, run.Rows,
            answered ? QueryOutcome.Answered : QueryOutcome.Failed, answered ? null : run.Attempt.Error, [], null);
        trace = trace with { Elements = world.Fingerprints(QuestionAnsweringService.ElementIds(world, trace)) };
        return new AnswerView(id, null, run.Question, new TraceView(trace, TraceFreshness.Agent, [], null), null, previous?.AskedAt ?? time.GetUtcNow(), AnswerView.AgentSource);
    }

    /// <summary>The paths between the named concepts; once the query ran, the alternative its tables show it used.</summary>
    private static IReadOnlyList<QueryPath> Paths(QueryWorld world, AgentRun run)
    {
        if (run.Links.Count == 0)
        {
            return [];
        }

        var paths = PathPlanner.Plan(world.Ontology, QuestionAnsweringService.RootFirst(world, run.Links));
        return run.Rows is not null && run.Attempt.Sql is { } ran ? QuestionAnsweringService.ResolvePaths(world, paths, ran) : paths;
    }

    private static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string Require(string? value, string field, int limit)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            throw new AgentToolException(UserError.Of("guard.empty"));
        }

        return text.Length <= limit ? text : throw new AgentToolException(UserError.Of("agent.tooLong", ("field", field), ("limit", Number(limit))));
    }

    private object? Cell(object? value) => value switch
    {
        string text => Shorten(text, settings.MaxCellLength),
        byte[] bytes => $"<{bytes.Length.ToString(CultureInfo.InvariantCulture)} bytes>",
        _ => value,
    };

    private string BaseUrl(AgentCaller caller) => (settings.PublicBaseUrl is { Length: > 0 } configured ? configured : caller.BaseUrl).TrimEnd('/');

    private void EnsureEnabled()
    {
        if (!settings.Enabled)
        {
            throw new AgentToolException(UserError.Of("agent.disabled"));
        }
    }

    private static string Shorten(string text, int limit) => text.Length <= limit ? text : string.Concat(text.AsSpan(0, limit), "…");

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
