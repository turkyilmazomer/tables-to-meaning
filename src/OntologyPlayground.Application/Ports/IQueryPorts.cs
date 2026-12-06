using OntologyPlayground.Application.Querying;

namespace OntologyPlayground.Application.Ports;

/// <summary>Reads a sample's ready-made questions (<c>questions.json</c>) and precomputed traces (<c>precomputed/queries.json</c>).</summary>
public interface IQuestionCatalog
{
    /// <summary>Finds the questions of a sample.</summary>
    /// <param name="sampleId">The sample.</param>
    /// <returns>The questions, or <see langword="null"/> when the sample has none.</returns>
    SampleQuestions? Find(string sampleId);

    /// <summary>Finds the precomputed traces of a sample, when they match the current prompt version and database.</summary>
    /// <param name="sampleId">The sample.</param>
    /// <returns>The traces, or <see langword="null"/>.</returns>
    PrecomputedQueries? Precomputed(string sampleId);
}

/// <summary>Free-text questions on the server's model: whether they are allowed and how many are left.</summary>
/// <param name="Enabled">The server answers free-text questions with its own model (otherwise only with a key the user brings).</param>
/// <param name="Remaining">Questions left today for this client (null when disabled).</param>
/// <param name="Limit">Questions per client per day (null when disabled).</param>
public sealed record QuotaStatus(bool Enabled, int? Remaining, int? Limit);

/// <summary>
/// The daily quota of free-text questions answered with the server's model, per client address and in total. Questions
/// asked with a key the user brings do not count.
/// </summary>
public interface IQueryQuota
{
    /// <summary>Returns the status for a client.</summary>
    /// <param name="clientAddress">The client's address (never stored as is).</param>
    /// <returns>The status.</returns>
    QuotaStatus Status(string clientAddress);

    /// <summary>Takes one question from the client's and the global quota.</summary>
    /// <param name="clientAddress">The client's address.</param>
    /// <returns><see langword="true"/> when a question was left.</returns>
    bool TryAcquire(string clientAddress);

    /// <summary>Gives a question back (the provider failed before answering).</summary>
    /// <param name="clientAddress">The client's address.</param>
    void Release(string clientAddress);
}

/// <summary>Quota settings (section <c>QueryQuota</c>). Off by default: free text needs a key the user brings.</summary>
public sealed class QueryQuotaSettings
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "QueryQuota";

    /// <summary>Default questions per client address per day.</summary>
    public const int DefaultPerIpPerDay = 3;

    /// <summary>Default questions per day in total.</summary>
    public const int DefaultGlobalPerDay = 30;

    /// <summary>Gets or sets a value indicating whether the server answers free-text questions with its own model.</summary>
    public bool Enabled { get; set; }

    /// <summary>Gets or sets the questions per client address per day.</summary>
    public int PerIpPerDay { get; set; } = DefaultPerIpPerDay;

    /// <summary>Gets or sets the questions per day in total.</summary>
    public int GlobalPerDay { get; set; } = DefaultGlobalPerDay;
}
