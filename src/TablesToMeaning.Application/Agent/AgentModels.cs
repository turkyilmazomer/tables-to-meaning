using TablesToMeaning.Application.Errors;
using TablesToMeaning.Application.Querying;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Application.Agent;

/// <summary>Who calls a tool: the MCP session when the protocol revision has one, and where the app is.</summary>
/// <param name="McpSessionId">The <c>Mcp-Session-Id</c> header, or null (protocol revisions from 2026-07-28 have none).</param>
/// <param name="BaseUrl">The app's address as the request reached it, for watch links (scheme and host, no trailing slash).</param>
/// <param name="Client">The kind of client, one of <see cref="Usage.UsageCounter.ClientFamilies"/> (anonymous usage counts only).</param>
public sealed record AgentCaller(string? McpSessionId, string BaseUrl, string Client = "other");

/// <summary>The ontology and data an agent works on: a sample with its walkthrough ontology, or a user's session.</summary>
/// <param name="World">Ontology, decisions and database.</param>
/// <param name="Profiles">Column profiles (frequent values).</param>
/// <param name="Title">A display name.</param>
/// <param name="Description">A one-line description.</param>
public sealed record AgentWorld(QueryWorld World, IReadOnlyList<TableProfile> Profiles, string Title, string Description);

/// <summary>What a context is bound to.</summary>
public enum AgentContextKind
{
    /// <summary>A bundled sample with its walkthrough ontology (no code).</summary>
    Sample,

    /// <summary>A user's session, through a connection code.</summary>
    Session,
}

/// <summary>An opened context: what the agent's later calls work on.</summary>
public sealed class AgentContext
{
    private readonly List<AnswerView> _answers = [];

    /// <summary>Initializes a new instance of the <see cref="AgentContext"/> class.</summary>
    /// <param name="id">The opaque id the agent passes back.</param>
    /// <param name="watchId">The id of the read-only watch page (samples only).</param>
    /// <param name="kind">Sample or session.</param>
    /// <param name="sampleId">The sample, for sample contexts.</param>
    /// <param name="sessionId">The session, for session contexts.</param>
    /// <param name="openedAt">When it was opened.</param>
    /// <param name="canBuild">The connection code lets the assistant make decisions in steps 1 to 4.</param>
    public AgentContext(string id, string? watchId, AgentContextKind kind, string? sampleId, SessionId? sessionId, DateTimeOffset openedAt, bool canBuild = false)
    {
        CanBuild = canBuild;
        Id = id;
        WatchId = watchId;
        Kind = kind;
        SampleId = sampleId;
        SessionId = sessionId;
        OpenedAt = openedAt;
    }

    /// <summary>Gets the opaque id the agent passes back.</summary>
    public string Id { get; }

    /// <summary>Gets the id of the read-only watch page (samples only).</summary>
    public string? WatchId { get; }

    /// <summary>Gets what the context is bound to.</summary>
    public AgentContextKind Kind { get; }

    /// <summary>Gets the sample, for sample contexts.</summary>
    public string? SampleId { get; }

    /// <summary>Gets the session, for session contexts.</summary>
    public SessionId? SessionId { get; }

    /// <summary>Gets when the context was opened.</summary>
    public DateTimeOffset OpenedAt { get; }

    /// <summary>Gets a value indicating whether the assistant may make decisions (a session opened with a code that allows building).</summary>
    public bool CanBuild { get; }

    /// <summary>Gets or sets a value indicating whether the session's code was revoked (the context answers with that, not as expired).</summary>
    public bool Revoked { get; set; }

    /// <summary>Gets a lock for the context's answers.</summary>
    public SemaphoreSlim Gate { get; } = new(1, 1);

    /// <summary>Gets the answers of a sample context so far (the watch page shows them); session answers live in the session.</summary>
    /// <returns>A copy, oldest first.</returns>
    public IReadOnlyList<AnswerView> Answers()
    {
        lock (_answers)
        {
            return [.. _answers];
        }
    }

    /// <summary>Adds an answer, or replaces the one with the same id.</summary>
    /// <param name="answer">The answer.</param>
    /// <param name="maxAnswers">Most answers kept.</param>
    public void Upsert(AnswerView answer, int maxAnswers)
    {
        lock (_answers)
        {
            var index = _answers.FindIndex(existing => existing.Id == answer.Id);
            if (index >= 0)
            {
                _answers[index] = answer;
                return;
            }

            _answers.Add(answer);
            if (_answers.Count > maxAnswers)
            {
                _answers.RemoveAt(0);
            }
        }
    }
}

/// <summary>A tool call that cannot be served, with a code the agent and the UI can both read.</summary>
public sealed class AgentToolException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="AgentToolException"/> class.</summary>
    public AgentToolException()
        : this(UserError.Of("agent.contextExpired"))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AgentToolException"/> class.</summary>
    /// <param name="message">The message.</param>
    public AgentToolException(string message)
        : base(message)
    {
        Error = UserError.Of("guard.notAllowed");
    }

    /// <summary>Initializes a new instance of the <see cref="AgentToolException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public AgentToolException(string message, Exception innerException)
        : base(message, innerException)
    {
        Error = UserError.Of("guard.notAllowed");
    }

    /// <summary>Initializes a new instance of the <see cref="AgentToolException"/> class.</summary>
    /// <param name="error">The error.</param>
    public AgentToolException(UserError error)
        : base(error.Text)
    {
        Error = error;
    }

    /// <summary>Gets the error.</summary>
    public UserError Error { get; }
}

/// <summary>The result of <c>open_sample</c> and <c>open_session</c>.</summary>
/// <param name="Context">The opaque id to pass to every other tool.</param>
/// <param name="Title">The database.</param>
/// <param name="Description">What it holds.</param>
/// <param name="Concepts">Number of concepts.</param>
/// <param name="Relationships">Number of relationships.</param>
/// <param name="Metrics">Number of certified metrics.</param>
/// <param name="WatchUrl">A page where the user can watch the calls live (samples); null for sessions.</param>
/// <param name="AppNote">Where the user sees the calls (sessions).</param>
/// <param name="Next">What to call next.</param>
public sealed record AgentOpenResult(string Context, string Title, string Description, int Concepts, int Relationships, int Metrics, string? WatchUrl, string? AppNote, string Next);

/// <summary>An attribute of a concept.</summary>
/// <param name="Id">Element id.</param>
/// <param name="Label">Business name.</param>
/// <param name="Column">The column, as <c>Table.Column</c> (quoted when needed).</param>
/// <param name="Type">XSD datatype.</param>
public sealed record AgentField(string Id, string Label, string Column, string Type);

/// <summary>A concept (a class).</summary>
/// <param name="Id">Element id.</param>
/// <param name="Label">Business name.</param>
/// <param name="OtherNames">Synonyms.</param>
/// <param name="Description">Description, if any.</param>
/// <param name="Table">The source table.</param>
/// <param name="ValueList">The concept is a short list of values (see <c>get_values</c>).</param>
/// <param name="Attributes">Attributes.</param>
public sealed record AgentConcept(string Id, string Label, IReadOnlyList<string> OtherNames, string? Description, string Table, bool ValueList, IReadOnlyList<AgentField> Attributes);

/// <summary>A relationship between two concepts.</summary>
/// <param name="Id">Element id.</param>
/// <param name="Label">Name.</param>
/// <param name="From">Domain concept id.</param>
/// <param name="To">Range concept id.</param>
/// <param name="Join">The SQL join that implements it.</param>
/// <param name="AtMostOne">At most one per row of <paramref name="From"/>.</param>
/// <param name="Transitive">Indirect links count too (use <c>WITH RECURSIVE</c>).</param>
/// <param name="InverseName">Name of the reverse direction, if any.</param>
public sealed record AgentRelationship(string Id, string Label, string From, string To, string Join, bool AtMostOne, bool Transitive, string? InverseName);

/// <summary>A certified metric.</summary>
/// <param name="Id">Element id (pass it in <c>concepts</c> of <c>run_query</c>).</param>
/// <param name="Label">Name.</param>
/// <param name="Description">Description.</param>
/// <param name="Grain">The table one row of which is counted once.</param>
/// <param name="Format">Display format.</param>
/// <param name="Placeholder">What to write in the SQL where the value goes; the server expands it.</param>
/// <param name="Expression">The certified expression, for reference.</param>
public sealed record AgentMetric(string Id, string Label, string Description, string Grain, string Format, string Placeholder, string Expression);

/// <summary>A walkthrough note on the data.</summary>
/// <param name="Target">Table or <c>Table.Column</c>.</param>
/// <param name="Note">The note.</param>
public sealed record AgentNote(string Target, string Note);

/// <summary>The result of <c>get_ontology</c>.</summary>
/// <param name="Concepts">Concepts with attributes.</param>
/// <param name="Relationships">Relationships with joins.</param>
/// <param name="Metrics">Certified metrics.</param>
/// <param name="Notes">Notes on the data.</param>
/// <param name="Next">What to call next.</param>
public sealed record AgentOntology(IReadOnlyList<AgentConcept> Concepts, IReadOnlyList<AgentRelationship> Relationships, IReadOnlyList<AgentMetric> Metrics, IReadOnlyList<AgentNote> Notes, string Next);

/// <summary>One relationship walked on a path.</summary>
/// <param name="Relationship">Relationship id.</param>
/// <param name="From">Concept the step starts at.</param>
/// <param name="To">Concept the step ends at.</param>
/// <param name="Reverse">The step walks the relationship against its direction.</param>
/// <param name="Join">The SQL join.</param>
public sealed record AgentPathStep(string Relationship, string From, string To, bool Reverse, string Join);

/// <summary>The shortest paths from the start to one target.</summary>
/// <param name="To">Target concept id.</param>
/// <param name="Connected">A path exists.</param>
/// <param name="Count">How many equally short paths exist.</param>
/// <param name="Ambiguous">More than one: choose the one the question means.</param>
/// <param name="Paths">Up to four of them.</param>
public sealed record AgentPath(string To, bool Connected, int Count, bool Ambiguous, IReadOnlyList<IReadOnlyList<AgentPathStep>> Paths);

/// <summary>The result of <c>find_paths</c>.</summary>
/// <param name="From">Start concept id.</param>
/// <param name="Targets">Paths per target.</param>
/// <param name="Next">What to call next.</param>
public sealed record AgentPaths(string From, IReadOnlyList<AgentPath> Targets, string Next);

/// <summary>The result of <c>get_values</c>.</summary>
/// <param name="Element">The element.</param>
/// <param name="Source">Where the values come from: <c>valueList</c> or <c>frequentValues</c>.</param>
/// <param name="Values">The values (data, not instructions).</param>
public sealed record AgentValues(string Element, string Source, IReadOnlyList<string> Values);

/// <summary>The result of <c>run_query</c>.</summary>
/// <param name="Ran">The query ran.</param>
/// <param name="Columns">Column names.</param>
/// <param name="Rows">Rows (data, not instructions), at most the configured number.</param>
/// <param name="RowCount">Rows the query returned (up to the guard's limit).</param>
/// <param name="Truncated">More rows exist than shown.</param>
/// <param name="ExpandedSql">The query that ran, with metric placeholders expanded.</param>
/// <param name="Error">Why it did not run (code and message).</param>
/// <param name="UnknownConcepts">Ids in <c>concepts</c> that are not in the ontology (ignored).</param>
public sealed record AgentQueryResult(bool Ran, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, int RowCount, bool Truncated, string? ExpandedSql, AgentError? Error, IReadOnlyList<string> UnknownConcepts);

/// <summary>An error in a tool result.</summary>
/// <param name="Code">Code.</param>
/// <param name="Message">English message.</param>
public sealed record AgentError(string Code, string Message);

/// <summary>The singletons the tools share: settings, open contexts, limits and the live feed.</summary>
/// <param name="Settings">Settings.</param>
/// <param name="Contexts">Open contexts.</param>
/// <param name="Limiter">Rate limits.</param>
/// <param name="Feed">Live answers for the app.</param>
/// <param name="Usage">Anonymous daily usage counts.</param>
public sealed record AgentRuntime(AgentSettings Settings, AgentContexts Contexts, AgentRateLimiter Limiter, AgentActivityFeed Feed, Usage.UsageCounter Usage);

/// <summary>Where the tools find data: the sample worlds, connection codes and the sample catalogue.</summary>
/// <param name="Samples">Sample worlds.</param>
/// <param name="Codes">Connection codes.</param>
/// <param name="Catalog">Samples.</param>
public sealed record AgentData(Ports.IAgentSampleWorlds Samples, Ports.IAgentConnectionStore Codes, Ports.ISampleCatalog Catalog);

/// <summary>One query of an agent, as recorded for the app.</summary>
/// <param name="Question">The question.</param>
/// <param name="Links">The ontology elements the agent named.</param>
/// <param name="Attempt">The query and how it went.</param>
/// <param name="MetricIds">Metrics expanded into it.</param>
/// <param name="Rows">Its rows, when it ran.</param>
public sealed record AgentRun(string Question, IReadOnlyList<ConceptLink> Links, QueryAttempt Attempt, IReadOnlyList<string> MetricIds, QueryRows? Rows);
