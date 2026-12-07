using System.Text.Json;
using TablesToMeaning.Application.Errors;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Metrics;
using TablesToMeaning.Domain.Querying;

namespace TablesToMeaning.Application.Querying;

/// <summary>
/// Answers a question. With the ontology: link the question's phrases to ontology elements (model), refuse when an
/// essential phrase has no element (coverage check), plan the paths between the linked concepts (deterministic), then
/// ask for one SELECT with only the relevant part of the ontology (model). Schema-only: ask for the SELECT with the
/// CREATE TABLE statements. Every query runs through the SQL guard; metric macros are expanded first. Up to
/// <see cref="MaxRepairRounds"/> follow-ups tell the model what went wrong.
/// </summary>
public sealed class QuestionAnsweringService(ISqlGuardedExecutor guard, SqlGuardSettings guardSettings)
{
    /// <summary>Repair rounds after the first SQL answer.</summary>
    public const int MaxRepairRounds = 2;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Answers a question.</summary>
    /// <param name="world">The ontology and data.</param>
    /// <param name="question">The question.</param>
    /// <param name="condition">What the model is given.</param>
    /// <param name="client">The model client.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The trace.</returns>
    public async Task<QueryTrace> AnswerAsync(QueryWorld world, string question, QueryCondition condition, ILlmClient client, CancellationToken cancellationToken)
    {
        var usage = new UsageCounter(client.Info);
        if (condition == QueryCondition.SchemaOnly)
        {
            var request = new SqlRequest(QueryPromptBuilder.SchemaOnlySqlSystem, QueryPromptBuilder.SchemaOnlySqlMessage(world.Schema, question), []);
            return await GenerateAsync(world, Empty(question, condition), request, client, usage, cancellationToken);
        }

        var (links, unlinked, declined) = await LinkAsync(world, question, client, usage, cancellationToken);
        var trace = Empty(question, condition) with { Links = links, Unlinked = unlinked };
        if (declined is not null)
        {
            return trace with { Outcome = QueryOutcome.Declined, Message = declined, Usage = usage.Build() };
        }

        if (links.Count == 0 || unlinked.Any(term => term.Essential))
        {
            return trace with { Outcome = QueryOutcome.NotCovered, Elements = world.Fingerprints(links.Select(link => link.ElementId)), Usage = usage.Build() };
        }

        var paths = PathPlanner.Plan(world.Ontology, RootFirst(world, links));
        var sqlRequest = new SqlRequest(QueryPromptBuilder.OntologySqlSystem, QueryPromptBuilder.OntologySqlMessage(world, question, links, paths), world.MacroMetrics);
        return await GenerateAsync(world, trace with { Paths = paths }, sqlRequest, client, usage, cancellationToken);
    }

    /// <summary>Runs a query the way a generated one runs (macros expanded, all tables readable, guard limits).</summary>
    /// <param name="world">The ontology and data.</param>
    /// <param name="sqlTemplate">The query, possibly with metric macros.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The expanded query, its rows, and the problem when it did not run.</returns>
    public async Task<(string? Sql, IReadOnlyList<string> MetricIds, QueryRows? Rows, string? Problem)> RunAsync(QueryWorld world, string sqlTemplate, CancellationToken cancellationToken)
    {
        var run = await RunCodedAsync(world, sqlTemplate, world.MacroMetrics, cancellationToken);
        return (run.Sql, run.MetricIds, run.Rows, run.Problem);
    }

    /// <summary>Runs a query; a guard refusal also comes back as a coded error for the UI (the problem stays English for the model).</summary>
    internal async Task<(string? Sql, IReadOnlyList<string> MetricIds, QueryRows? Rows, string? Problem, UserError? Error)> RunCodedAsync(
        QueryWorld world, string sqlTemplate, IReadOnlyList<MacroMetric> metrics, CancellationToken cancellationToken)
    {
        var expansion = MetricMacros.Expand(sqlTemplate, metrics, world.Schema);
        if (expansion.Sql is null)
        {
            return (null, [], null, expansion.Error, null);
        }

        var policy = new GuardPolicy([.. world.Schema.Tables.Select(table => table.Name)], guardSettings.Timeout, guardSettings.MaxRows);
        var result = await guard.ExecuteAsync(world.DatabasePath, expansion.Sql, policy, cancellationToken);
        return result.Succeeded
            ? (expansion.Sql, expansion.MetricIds, new QueryRows(result.Columns, result.Rows, result.Truncated), null, null)
            : (expansion.Sql, expansion.MetricIds, null, result.Message ?? "The query did not run.", result.UserError);
    }

    /// <summary>
    /// The ontology elements a trace relies on: linked elements and the classes they belong to (a metric's grain and
    /// tables, an attribute's concept), path relationships and classes (of every equally short path while it is not known
    /// which one the query used), and metrics used.
    /// </summary>
    /// <param name="world">The ontology.</param>
    /// <param name="trace">The trace.</param>
    /// <returns>Element ids.</returns>
    public static IEnumerable<string> ElementIds(QueryWorld world, QueryTrace trace) =>
        trace.Links.Select(link => link.ElementId)
            .Concat(trace.Links.SelectMany(link => world.Elements.TryGetValue(link.ElementId, out var element) ? element.ClassIds : []))
            .Concat(trace.Paths.SelectMany(path => path.CandidatePaths().SelectMany(steps => steps.SelectMany(step => new[] { step.PropertyId, step.FromClassId, step.ToClassId }))))
            .Concat(trace.MetricIds.Select(QueryWorld.MetricElementId));

    private async Task<QueryTrace> GenerateAsync(QueryWorld world, QueryTrace trace, SqlRequest request, ILlmClient client, UsageCounter usage, CancellationToken cancellationToken)
    {
        var messages = new List<LlmMessage> { new(LlmRole.User, request.Message) };
        var attempts = new List<QueryAttempt>();
        string? problem = null;
        for (var round = 0; round <= MaxRepairRounds; round++)
        {
            var completion = await client.CompleteJsonAsync(new LlmRequest(request.System, messages, QueryPromptBuilder.SqlSchema, QueryPromptBuilder.MaxOutputTokens), cancellationToken);
            usage.Add(completion);
            if (completion.Refusal is not null)
            {
                return trace with { Attempts = attempts, Outcome = QueryOutcome.Declined, Message = $"The model declined ({completion.Refusal}).", Usage = usage.Build() };
            }

            var answer = Parse<SqlAnswer>(completion.Json, out problem);
            if (answer is { Sql: { Length: > 0 } template })
            {
                var (sql, metricIds, rows, runProblem, runError) = await RunCodedAsync(world, template, request.Metrics, cancellationToken);
                attempts.Add(new QueryAttempt(template, sql, runProblem, runError));
                if (rows is not null)
                {
                    var answered = trace with { Paths = ResolvePaths(world, trace.Paths, sql!), Attempts = attempts, SqlTemplate = template, Sql = sql, MetricIds = metricIds, Explanation = answer.Explanation, Result = rows, Outcome = QueryOutcome.Answered, Usage = usage.Build() };
                    return answered with { Elements = trace.Condition == QueryCondition.Ontology ? world.Fingerprints(ElementIds(world, answered)) : [] };
                }

                problem = runProblem;
            }
            else
            {
                problem ??= "The answer has no query.";
            }

            messages.Add(new LlmMessage(LlmRole.Assistant, completion.Json));
            messages.Add(new LlmMessage(LlmRole.User, QueryPromptBuilder.RepairMessage(problem!)));
        }

        var failed = trace with { Attempts = attempts, Outcome = QueryOutcome.Failed, Message = problem, Usage = usage.Build() };
        return failed with { Elements = trace.Condition == QueryCondition.Ontology ? world.Fingerprints(ElementIds(world, failed)) : [] };
    }

    /// <summary>Marks, for each ambiguous path, the alternative the query's tables show it used (see <see cref="PathPlanner.Resolve"/>).</summary>
    /// <param name="world">The ontology and schema.</param>
    /// <param name="paths">The planned paths.</param>
    /// <param name="sql">The expanded query.</param>
    /// <returns>The paths, resolved where possible.</returns>
    public static IReadOnlyList<QueryPath> ResolvePaths(QueryWorld world, IReadOnlyList<QueryPath> paths, string sql)
    {
        if (!paths.Any(path => path.Alternatives is { Count: > 1 }))
        {
            return paths;
        }

        var (tokens, error) = MetricExpressionLexer.TokenizeQuery(sql);
        return error is null
            ? PathPlanner.Resolve(paths, world.Ontology, [.. SqlTableReferences.Find(tokens, world.Schema).Select(reference => reference.Table)])
            : paths;
    }

    private static async Task<(IReadOnlyList<ConceptLink> Links, IReadOnlyList<UnlinkedTerm> Unlinked, string? Declined)> LinkAsync(
        QueryWorld world, string question, ILlmClient client, UsageCounter usage, CancellationToken cancellationToken)
    {
        var messages = new List<LlmMessage> { new(LlmRole.User, QueryPromptBuilder.LinkMessage(world, question)) };
        for (var round = 0; round <= MaxRepairRounds; round++)
        {
            var completion = await client.CompleteJsonAsync(new LlmRequest(QueryPromptBuilder.LinkSystem, messages, QueryPromptBuilder.LinkSchema, QueryPromptBuilder.MaxOutputTokens), cancellationToken);
            usage.Add(completion);
            if (completion.Refusal is not null)
            {
                return ([], [], $"The model declined ({completion.Refusal}).");
            }

            if (Parse<LinkAnswer>(completion.Json, out var problem) is { } answer)
            {
                var links = (answer.Links ?? [])
                    .Select(link => world.Elements.TryGetValue(link.ElementId, out var element) ? new ConceptLink(link.Text, element.Id, element.Kind, element.Label) : null)
                    .OfType<ConceptLink>()
                    .DistinctBy(link => (link.Text, link.ElementId))
                    .ToList();
                var unlinked = (answer.Unlinked ?? []).Select(term => new UnlinkedTerm(term.Text, term.Essential)).ToList();
                return (links, unlinked, null);
            }

            messages.Add(new LlmMessage(LlmRole.Assistant, completion.Json));
            messages.Add(new LlmMessage(LlmRole.User, QueryPromptBuilder.RepairMessage(problem!)));
        }

        return ([], [], null);
    }

    /// <summary>
    /// Classes in path order: a linked metric's grain first (paths start where the metric counts), then every other table
    /// the metric reads, then the rest.
    /// </summary>
    public static IReadOnlyList<string> RootFirst(QueryWorld world, IReadOnlyList<ConceptLink> links)
    {
        var elements = links.Select(link => world.Elements[link.ElementId]).ToList();
        var metricClasses = elements.Where(element => element.Kind == LinkKind.Metric).SelectMany(element => element.ClassIds);
        var others = elements.Where(element => element.Kind is not (LinkKind.Metric or LinkKind.Value)).SelectMany(element => element.ClassIds);
        return [.. metricClasses.Concat(others).Distinct(StringComparer.Ordinal)];
    }

    private static T? Parse<T>(string json, out string? problem)
        where T : class
    {
        try
        {
            var value = JsonSerializer.Deserialize<T>(json, Json);
            problem = value is null ? "The answer was empty." : null;
            return value;
        }
        catch (JsonException exception)
        {
            problem = $"The answer is not valid JSON for the schema ({exception.Message}).";
            return null;
        }
    }

    private static QueryTrace Empty(string question, QueryCondition condition) =>
        new(question, condition, [], [], [], [], null, null, [], null, null, QueryOutcome.Failed, null, [], null);

    private sealed record SqlRequest(string System, string Message, IReadOnlyList<MacroMetric> Metrics);

    private sealed record SqlAnswer(string? Sql, string? Explanation);

    private sealed record LinkAnswer(IReadOnlyList<LinkItem>? Links, IReadOnlyList<UnlinkedItem>? Unlinked);

    private sealed record LinkItem(string Text, string ElementId);

    private sealed record UnlinkedItem(string Text, bool Essential);

    /// <summary>Adds up model calls.</summary>
    private sealed class UsageCounter(LlmProviderInfo info)
    {
        private readonly SortedSet<string> _served = new(StringComparer.Ordinal);
        private long _input;
        private long _output;
        private int _calls;

        public void Add(LlmCompletion completion)
        {
            _served.Add(completion.ServedModel);
            _input += completion.InputTokens;
            _output += completion.OutputTokens;
            _calls++;
        }

        public QueryUsage Build() => new(info.Provider, info.Model, [.. _served], _input, _output, _calls, QueryPromptBuilder.Version);
    }
}
