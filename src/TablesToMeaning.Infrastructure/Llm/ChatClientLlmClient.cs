using System.Text.Json;
using Microsoft.Extensions.AI;
using TablesToMeaning.Application.Ports;

namespace TablesToMeaning.Infrastructure.Llm;

/// <summary>
/// OpenAI-compatible endpoints and local Ollama through <see cref="IChatClient"/> (Microsoft.Extensions.AI), with a
/// JSON-schema response format.
/// </summary>
internal sealed class ChatClientLlmClient(LlmProviderInfo info, IChatClient chat) : ILlmClient, IDisposable
{
    private const string SchemaName = "table_suggestions";

    public LlmProviderInfo Info { get; } = info;

    public async Task<LlmCompletion> CompleteJsonAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        using var schema = JsonDocument.Parse(request.JsonSchema);
        var messages = new List<ChatMessage> { new(ChatRole.System, request.System) };
        messages.AddRange(request.Messages.Select(message => new ChatMessage(message.Role == LlmRole.User ? ChatRole.User : ChatRole.Assistant, message.Text)));
        var options = new ChatOptions
        {
            ResponseFormat = ChatResponseFormat.ForJsonSchema(schema.RootElement.Clone(), SchemaName),
            MaxOutputTokens = request.MaxOutputTokens,
        };

        var response = await chat.GetResponseAsync(messages, options, cancellationToken);
        return new LlmCompletion(
            response.Text,
            response.ModelId ?? Info.Model,
            response.Usage?.InputTokenCount ?? 0,
            response.Usage?.OutputTokenCount ?? 0);
    }

    public void Dispose() => chat.Dispose();
}
