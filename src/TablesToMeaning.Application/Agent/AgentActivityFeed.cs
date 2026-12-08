using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using TablesToMeaning.Application.Querying;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Agent;

/// <summary>A decision the assistant made or a step it completed through the build tools; the app reloads the step.</summary>
/// <param name="Step">The step, in camelCase as the API names it.</param>
/// <param name="TargetId">The item, or null when the step was completed.</param>
public sealed record AgentDecisionActivity(string Step, string? TargetId);

/// <summary>
/// Live activity of agents for the app: a session's page and a sample context's watch page subscribe and receive every
/// answer the agent's queries add or update (<see cref="AnswerView"/>) and every decision it makes
/// (<see cref="AgentDecisionActivity"/>). Nothing is kept here; a page that subscribes late reads the state first.
/// </summary>
public sealed class AgentActivityFeed
{
    private const int Capacity = 32;

    private readonly ConcurrentDictionary<string, ConcurrentDictionary<Guid, Channel<object>>> _subscribers = new(StringComparer.Ordinal);

    /// <summary>The feed key of a session.</summary>
    /// <param name="sessionId">The session.</param>
    /// <returns>The key.</returns>
    public static string SessionKey(SessionId sessionId) => "session:" + sessionId.Value;

    /// <summary>The feed key of a watch page.</summary>
    /// <param name="watchId">The watch id.</param>
    /// <returns>The key.</returns>
    public static string WatchKey(string watchId) => "watch:" + watchId;

    /// <summary>Sends an answer or a decision to the subscribers of a key.</summary>
    /// <param name="key">The key.</param>
    /// <param name="activity">An <see cref="AnswerView"/> or an <see cref="AgentDecisionActivity"/>.</param>
    public void Publish(string key, object activity)
    {
        if (!_subscribers.TryGetValue(key, out var channels))
        {
            return;
        }

        foreach (var channel in channels.Values)
        {
            channel.Writer.TryWrite(activity);
        }
    }

    /// <summary>Streams the activity published for a key until cancellation.</summary>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Answers and decisions.</returns>
    public async IAsyncEnumerable<object> SubscribeAsync(string key, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = Channel.CreateBounded<object>(new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.DropOldest });
        var id = Guid.NewGuid();
        var channels = _subscribers.GetOrAdd(key, _ => new ConcurrentDictionary<Guid, Channel<object>>());
        channels[id] = channel;
        try
        {
            await foreach (var activity in channel.Reader.ReadAllAsync(cancellationToken))
            {
                yield return activity;
            }
        }
        finally
        {
            channels.TryRemove(id, out _);
            if (channels.IsEmpty)
            {
                _subscribers.TryRemove(new KeyValuePair<string, ConcurrentDictionary<Guid, Channel<object>>>(key, channels));
            }
        }
    }
}
