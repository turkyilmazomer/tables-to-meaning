using System.Collections.Concurrent;
using Microsoft.Extensions.AI;
using OllamaSharp;

namespace TablesToMeaning.Infrastructure.Llm;

/// <summary>
/// Ollama chat clients. Local models on ordinary hardware generate around 20 tokens per second, so one table can take
/// minutes: the HTTP timeout is far above the 100-second <see cref="HttpClient"/> default. One <see cref="HttpClient"/>
/// is shared per endpoint; <see cref="OllamaApiClient"/> does not dispose a client it was given.
/// </summary>
internal static class OllamaChatClients
{
    public const string DefaultEndpoint = "http://localhost:11434";

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(15);

    private static readonly ConcurrentDictionary<Uri, HttpClient> HttpClients = new();

    public static IChatClient Create(string? endpoint, string model)
    {
        var uri = new Uri(string.IsNullOrWhiteSpace(endpoint) ? DefaultEndpoint : endpoint);
        var http = HttpClients.GetOrAdd(uri, address => new HttpClient { BaseAddress = address, Timeout = RequestTimeout });
        return new OllamaApiClient(http, model);
    }
}
