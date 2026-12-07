using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using TablesToMeaning.Application.Querying;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Agent;

/// <summary>
/// Live answers of agents for the app: a session's page and a sample context's watch page subscribe and receive every
/// answer the agent's queries add or update. Nothing is kept here; a page that subscribes late reads the answers first.
/// </summary>
public sealed class AgentActivityFeed
{
    private const int Capacity = 32;

    private readonly ConcurrentDictionary<string, ConcurrentDictionary<Guid, Channel<AnswerView>>> _subscribers = new(StringComparer.Ordinal);

    /// <summary>The feed key of a session.</summary>
    /// <param name="sessionId">The session.</param>
    /// <returns>The key.</returns>
    public static string SessionKey(SessionId sessionId) => "session:" + sessionId.Value;

    /// <summary>The feed key of a watch page.</summary>
    /// <param name="watchId">The watch id.</param>
    /// <returns>The key.</returns>
    public static string WatchKey(string watchId) => "watch:" + watchId;

    /// <summary>Sends an answer to the subscribers of a key.</summary>
    /// <param name="key">The key.</param>
    /// <param name="answer">The answer.</param>
    public void Publish(string key, AnswerView answer)
    {
        if (!_subscribers.TryGetValue(key, out var channels))
        {
            return;
        }

        foreach (var channel in channels.Values)
        {
            channel.Writer.TryWrite(answer);
        }
    }

    /// <summary>Streams answers published for a key until cancellation.</summary>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The answers.</returns>
    public async IAsyncEnumerable<AnswerView> SubscribeAsync(string key, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = Channel.CreateBounded<AnswerView>(new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.DropOldest });
        var id = Guid.NewGuid();
        var channels = _subscribers.GetOrAdd(key, _ => new ConcurrentDictionary<Guid, Channel<AnswerView>>());
        channels[id] = channel;
        try
        {
            await foreach (var answer in channel.Reader.ReadAllAsync(cancellationToken))
            {
                yield return answer;
            }
        }
        finally
        {
            channels.TryRemove(id, out _);
            if (channels.IsEmpty)
            {
                _subscribers.TryRemove(new KeyValuePair<string, ConcurrentDictionary<Guid, Channel<AnswerView>>>(key, channels));
            }
        }
    }
}
