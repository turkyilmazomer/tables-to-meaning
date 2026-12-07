using System.Globalization;

namespace TablesToMeaning.Application.Usage;

/// <summary>The counts of one UTC day.</summary>
/// <param name="Date">The day, <c>yyyy-MM-dd</c>.</param>
/// <param name="Counts">Counts by key.</param>
public sealed record UsageDay(string Date, IReadOnlyDictionary<string, long> Counts);

/// <summary>
/// Anonymous daily usage counts: how many agent conversations (contexts) were opened, on which sample, from which kind of
/// client, how many queries ran or failed, and how many app sessions were opened. Keys come from a fixed set, so nothing
/// a user types becomes a key; no address, id, question or value is ever counted. Days older than
/// <see cref="RetentionDays"/> are dropped.
/// </summary>
public sealed class UsageCounter(TimeProvider time)
{
    /// <summary>Days kept.</summary>
    public const int RetentionDays = 90;

    /// <summary>The client families an agent is counted under.</summary>
    public static readonly IReadOnlyList<string> ClientFamilies = ["claude-ai", "claude-code", "vscode", "cursor", "other"];

    private readonly SortedDictionary<string, Dictionary<string, long>> _days = new(StringComparer.Ordinal);
    private bool _dirty;

    /// <summary>Gets a value indicating whether counts changed since the last <see cref="MarkSaved"/>.</summary>
    public bool Dirty
    {
        get
        {
            lock (_days)
            {
                return _dirty;
            }
        }
    }

    /// <summary>The key of an agent context opened on a sample.</summary>
    /// <param name="sampleId">The sample.</param>
    /// <returns>The key.</returns>
    public static string AgentSample(string sampleId) => "mcp.contexts.sample." + sampleId;

    /// <summary>The key of an agent client family.</summary>
    /// <param name="family">One of <see cref="ClientFamilies"/>.</param>
    /// <returns>The key.</returns>
    public static string AgentClient(string family) => "mcp.clients." + (ClientFamilies.Contains(family, StringComparer.Ordinal) ? family : "other");

    /// <summary>The key of an app session opened on a sample.</summary>
    /// <param name="sampleId">The sample.</param>
    /// <returns>The key.</returns>
    public static string AppSample(string sampleId) => "app.sessions.sample." + sampleId;

    /// <summary>Key: an agent context opened on the user's own session.</summary>
    public const string AgentSession = "mcp.contexts.session";

    /// <summary>Key: a query of an agent ran.</summary>
    public const string AgentQueryRan = "mcp.queries.ran";

    /// <summary>Key: a query of an agent was refused or failed.</summary>
    public const string AgentQueryFailed = "mcp.queries.failed";

    /// <summary>Key: an app session opened on an uploaded database.</summary>
    public const string AppUpload = "app.sessions.upload";

    /// <summary>Adds one to a key for today.</summary>
    /// <param name="key">The key (see the key helpers and constants).</param>
    public void Add(string key)
    {
        var today = time.GetUtcNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        lock (_days)
        {
            if (!_days.TryGetValue(today, out var counts))
            {
                counts = new Dictionary<string, long>(StringComparer.Ordinal);
                _days[today] = counts;
                Prune();
            }

            counts[key] = counts.GetValueOrDefault(key) + 1;
            _dirty = true;
        }
    }

    /// <summary>The counts so far, oldest day first.</summary>
    /// <returns>A copy.</returns>
    public IReadOnlyList<UsageDay> Snapshot()
    {
        lock (_days)
        {
            return [.. _days.Select(day => new UsageDay(day.Key, new SortedDictionary<string, long>(day.Value, StringComparer.Ordinal)))];
        }
    }

    /// <summary>Adds counts read from storage (at start-up) to the ones counted since.</summary>
    /// <param name="days">Stored days.</param>
    public void Load(IEnumerable<UsageDay> days)
    {
        lock (_days)
        {
            foreach (var day in days)
            {
                if (!_days.TryGetValue(day.Date, out var counts))
                {
                    counts = new Dictionary<string, long>(StringComparer.Ordinal);
                    _days[day.Date] = counts;
                }

                foreach (var (key, value) in day.Counts)
                {
                    counts[key] = counts.GetValueOrDefault(key) + value;
                }
            }

            Prune();
        }
    }

    /// <summary>Marks the counts as stored.</summary>
    public void MarkSaved()
    {
        lock (_days)
        {
            _dirty = false;
        }
    }

    private void Prune()
    {
        var oldest = time.GetUtcNow().AddDays(-RetentionDays).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        foreach (var stale in _days.Keys.Where(date => string.CompareOrdinal(date, oldest) < 0).ToList())
        {
            _days.Remove(stale);
        }
    }
}
