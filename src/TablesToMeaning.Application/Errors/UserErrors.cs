using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace TablesToMeaning.Application.Errors;

/// <summary>
/// An error the user sees, as a code and parameters: the UI words it from its resources (<c>error.{code}</c>), and
/// <see cref="Text"/> is the English fallback the API also sends as the problem title.
/// </summary>
/// <param name="Code">Error code, for example <c>upload.tooManyRows</c>.</param>
/// <param name="Parameters">Values for the placeholders.</param>
public sealed record UserError(string Code, IReadOnlyDictionary<string, string> Parameters)
{
    /// <summary>Creates an error.</summary>
    /// <param name="code">The code (one of <see cref="UserErrors.Templates"/>).</param>
    /// <param name="parameters">Name and value pairs.</param>
    /// <returns>The error.</returns>
    public static UserError Of(string code, params (string Name, string Value)[] parameters) =>
        new(code, parameters.ToDictionary(parameter => parameter.Name, parameter => parameter.Value, StringComparer.Ordinal));

    /// <summary>Gets the English text.</summary>
    public string Text => UserErrors.Text(Code, Parameters);
}

/// <summary>
/// English texts of the user-facing error codes: uploads refused, the SQL guard, rate limits and quotas, expired
/// sessions and the general outcome of a request. A test checks that the UI resources have the same codes and
/// placeholders.
/// </summary>
public static partial class UserErrors
{
    /// <summary>Templates by code; placeholders are <c>{name}</c>.</summary>
    public static readonly FrozenDictionary<string, string> Templates = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["session.expired"] = "Session not found or expired.",
        ["session.busy"] = "Too many sessions are being prepared. Try again shortly.",
        ["session.unknownSample"] = "Unknown sample.",
        ["outcome.itemNotFound"] = "No such item in this step.",
        ["outcome.invalidAnswer"] = "The answer is invalid.",
        ["outcome.notReady"] = "The pipeline has not finished yet.",
        ["outcome.stepReadOnly"] = "This step is completed and read-only.",
        ["outcome.stepIncomplete"] = "Some items still need an answer.",
        ["outcome.stepNotAvailable"] = "This step is not available yet.",
        ["outcome.providerUnavailable"] = "No AI provider is configured.",
        ["outcome.providerFailed"] = "The AI provider could not be reached. Check the provider settings or your key.",
        ["quota.exceeded"] = "No free questions are left today. Add your own key to keep asking.",
        ["limit.rate"] = "Too many requests. Wait a minute and try again.",
        ["upload.noForm"] = "Send the database as multipart form data in the file field.",
        ["upload.unreadableForm"] = "The upload could not be read as multipart form data.",
        ["upload.noFile"] = "Choose a SQLite database file to upload.",
        ["upload.tooLarge"] = "The database is larger than the {limitMb} MB limit.",
        ["upload.notFound"] = "The database file was not found.",
        ["upload.notSqlite"] = "The file is not a SQLite database.",
        ["upload.tooManyTables"] = "The database has {tables} tables; the limit is {limit}.",
        ["upload.tooManyRows"] = "The database has {rows} rows; the limit is {limit}.",
        ["upload.unreadable"] = "The database could not be read.",
        ["upload.integrity"] = "The database failed the integrity check.",
        ["upload.virtualTables"] = "The database uses virtual tables (for example full-text search), which are not supported.",
        ["guard.empty"] = "Enter a query.",
        ["guard.invalid"] = "The query is not valid SQL: {detail}",
        ["guard.multipleStatements"] = "Only one statement is allowed.",
        ["guard.timeout"] = "The query ran longer than {seconds} seconds.",
        ["guard.readsTable"] = "The query reads {table}, which it may not use.",
        ["guard.function"] = "The function {name} is not allowed.",
        ["guard.action"] = "{action} is not allowed; only reading queries can run.",
        ["guard.notAllowed"] = "The query is not allowed.",
        ["account.invalidEmail"] = "Enter a valid e-mail address.",
        ["account.emailBudget"] = "Today's e-mail limit is reached. Try again tomorrow.",
        ["account.sendFailed"] = "The e-mail could not be sent. Try again in a few minutes.",
        ["account.linkInvalid"] = "This link is not valid: it was already used, it expired, or it was copied incompletely. Ask for a new one.",
        ["account.signInRequired"] = "Sign in to do this.",
        ["account.quota"] = "Your account already keeps {max} ontologies. Delete one to save another.",
        ["account.ownedByOther"] = "This ontology belongs to another account.",
        ["account.storageFull"] = "The server's storage is nearly full; new ontologies cannot be saved right now.",
        ["agent.disabled"] = "The MCP tools are turned off on this server.",
        ["agent.unknownSample"] = "Unknown sample {sample}. Use chinook, northwind or aero.",
        ["agent.sampleUnavailable"] = "The sample {sample} is still being prepared. Try again in a few seconds.",
        ["agent.codeInvalid"] = "This connection code is not valid: it was revoked, its session expired, or it was mistyped. Create a new one in the app (step 5).",
        ["agent.stepsIncomplete"] = "Finish steps 1 to 4 in the app before connecting an agent to this session.",
        ["agent.contextExpired"] = "This context expired or is unknown. Call open_sample or open_session again.",
        ["agent.unknownElement"] = "Unknown ontology element {id}. Use the ids from get_ontology.",
        ["agent.notValueList"] = "{id} is a concept, not a list of values. Pass one of its attribute ids to get its most frequent values.",
        ["agent.tooLong"] = "{field} is longer than {limit} characters.",
        ["agent.tooMany"] = "{field} lists more than {limit} items.",
        ["agent.rate"] = "Too many {action} calls in this {scope}. Wait a minute and try again.",
        ["agent.busy"] = "The server has reached its limit of open contexts or queries. Try again in a minute.",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>The English text of a code with its parameters (unknown placeholders stay as written).</summary>
    /// <param name="code">The code.</param>
    /// <param name="parameters">The parameters.</param>
    /// <returns>The text, or the code when it is unknown.</returns>
    public static string Text(string code, IReadOnlyDictionary<string, string> parameters) =>
        Templates.TryGetValue(code, out var template)
            ? PlaceholderRegex().Replace(template, match => parameters.TryGetValue(match.Groups[1].Value, out var value) ? value : match.Value)
            : code;

    /// <summary>The placeholder names of a template.</summary>
    /// <param name="template">The template.</param>
    /// <returns>Names in order of first use.</returns>
    public static IReadOnlyList<string> Placeholders(string template) =>
        [.. PlaceholderRegex().Matches(template).Select(match => match.Groups[1].Value).Distinct(StringComparer.Ordinal)];

    [GeneratedRegex(@"\{(\w+)\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex PlaceholderRegex();
}
