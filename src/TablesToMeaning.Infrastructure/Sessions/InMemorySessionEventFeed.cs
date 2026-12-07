using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Infrastructure.Sessions;

/// <summary>
/// Keeps each session's pipeline events in memory. Subscribers get the history first, then live events,
/// without gaps or duplicates; the stream ends at the first terminal event.
/// </summary>
internal sealed class InMemorySessionEventFeed : ISessionEventFeed
{
    private readonly ConcurrentDictionary<string, SessionEvents> _sessions = new(StringComparer.Ordinal);

    public PipelineEvent Publish(SessionId sessionId, PipelineEvent pipelineEvent) =>
        _sessions.GetOrAdd(sessionId.Value, _ => new SessionEvents()).Publish(pipelineEvent);

    public IAsyncEnumerable<PipelineEvent> SubscribeAsync(SessionId sessionId, CancellationToken cancellationToken) =>
        _sessions.GetOrAdd(sessionId.Value, _ => new SessionEvents()).SubscribeAsync(cancellationToken);

    public void Remove(SessionId sessionId)
    {
        if (_sessions.TryRemove(sessionId.Value, out var events))
        {
            events.Close();
        }
    }

    private sealed class SessionEvents
    {
        private readonly Lock _gate = new();
        private readonly List<PipelineEvent> _history = [];
        private readonly List<Channel<PipelineEvent>> _subscribers = [];
        private bool _closed;

        public PipelineEvent Publish(PipelineEvent pipelineEvent)
        {
            lock (_gate)
            {
                var published = pipelineEvent with { Sequence = _history.Count + 1 };
                if (_closed)
                {
                    return published;
                }

                _history.Add(published);
                foreach (var subscriber in _subscribers)
                {
                    subscriber.Writer.TryWrite(published);
                }

                if (published.IsTerminal)
                {
                    CloseSubscribers();
                }

                return published;
            }
        }

        public async IAsyncEnumerable<PipelineEvent> SubscribeAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            PipelineEvent[] history;
            Channel<PipelineEvent>? live = null;
            lock (_gate)
            {
                history = [.. _history];
                if (!_closed)
                {
                    live = Channel.CreateUnbounded<PipelineEvent>(new UnboundedChannelOptions { SingleReader = true });
                    _subscribers.Add(live);
                }
            }

            try
            {
                foreach (var pipelineEvent in history)
                {
                    yield return pipelineEvent;
                }

                if (live is null)
                {
                    yield break;
                }

                await foreach (var pipelineEvent in live.Reader.ReadAllAsync(cancellationToken))
                {
                    yield return pipelineEvent;
                }
            }
            finally
            {
                if (live is not null)
                {
                    lock (_gate)
                    {
                        _subscribers.Remove(live);
                    }
                }
            }
        }

        public void Close()
        {
            lock (_gate)
            {
                CloseSubscribers();
            }
        }

        private void CloseSubscribers()
        {
            _closed = true;
            foreach (var subscriber in _subscribers)
            {
                subscriber.Writer.TryComplete();
            }

            _subscribers.Clear();
        }
    }
}
