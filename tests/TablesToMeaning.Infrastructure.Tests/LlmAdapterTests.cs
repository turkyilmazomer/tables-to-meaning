using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using TablesToMeaning.Application.Llm;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Infrastructure.Llm;

namespace TablesToMeaning.Infrastructure.Tests;

/// <summary>The provider adapters, exercised without network access.</summary>
public sealed class LlmAdapterTests
{
    private const string Answer = """{"role":null}""";

    private static readonly LlmRequest Request = new(
        "System prompt.",
        [new LlmMessage(LlmRole.User, "First."), new LlmMessage(LlmRole.Assistant, "Answer."), new LlmMessage(LlmRole.User, "Fix it.")],
        PromptBuilder.JsonSchema,
        LlmSuggestionService.MaxOutputTokens);

    private static readonly Func<string, string?> OutsideCi = _ => null;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void The_default_configuration_has_no_provider_and_creates_no_client()
    {
        var factory = Factory(new LlmOptions());

        factory.Configured.ShouldBeNull();
        factory.Create(null, null).ShouldBeNull();
        factory.Create("   ", null).ShouldBeNull();
    }

    [Fact]
    public void A_key_the_user_brings_selects_Claude_when_no_provider_is_configured()
    {
        var client = Factory(new LlmOptions()).Create("sk-user", null).ShouldBeOfType<AnthropicLlmClient>();

        client.Info.ShouldBe(new LlmProviderInfo("Anthropic", "claude-sonnet-5-5", 2m, 10m));
    }

    [Fact]
    public void Claude_offers_Sonnet_by_default_and_Opus_as_an_option_at_their_list_prices()
    {
        var factory = Factory(new LlmOptions { Provider = LlmProvider.Anthropic });

        factory.Models.ShouldBe(
        [
            new LlmProviderInfo("Anthropic", "claude-sonnet-5-5", 2m, 10m),
            new LlmProviderInfo("Anthropic", "claude-opus-5-5", 4m, 20m),
        ]);
        factory.Create(null, "claude-opus-5-5").ShouldBeOfType<AnthropicLlmClient>().Info.Model.ShouldBe("claude-opus-5-5");
        Should.Throw<ArgumentException>(() => factory.Create(null, "gpt-test")).Message.ShouldContain("Unknown model");
    }

    [Fact]
    public void A_configured_model_comes_first_and_configured_prices_apply_only_to_it()
    {
        var factory = Factory(new LlmOptions { Provider = LlmProvider.Anthropic, Model = "claude-opus-5-5", InputPricePerMillion = 3m, OutputPricePerMillion = 15m });

        factory.Models.Select(model => (model.Model, model.InputPricePerMillion, model.OutputPricePerMillion)).ShouldBe(
        [
            ("claude-opus-5-5", 3m, 15m),
            ("claude-sonnet-5-5", 2m, 10m),
        ]);
        Factory(new LlmOptions { Provider = LlmProvider.Anthropic, Model = "claude-custom" }).Configured.ShouldBe(new LlmProviderInfo("Anthropic", "claude-custom", 0, 0));
    }

    [Fact]
    public void Ollama_runs_locally_at_no_cost()
    {
        var factory = Factory(new LlmOptions { Provider = LlmProvider.Ollama, Model = "qwen3:8b" });

        factory.Configured.ShouldBe(new LlmProviderInfo("Ollama", "qwen3:8b", 0, 0));
        factory.Models.ShouldBe([new LlmProviderInfo("Ollama", "qwen3:8b", 0, 0)]);
        using var client = factory.Create(null, null).ShouldBeOfType<ChatClientLlmClient>();
        client.Info.Model.ShouldBe("qwen3:8b");
    }

    [Theory]
    [InlineData(null, "http://localhost:11434/")]
    [InlineData("http://host.docker.internal:11434", "http://host.docker.internal:11434/")]
    public void Ollama_clients_use_the_configured_endpoint_and_model(string? endpoint, string expected)
    {
        using var client = OllamaChatClients.Create(endpoint, "qwen3:8b").ShouldBeOfType<OllamaSharp.OllamaApiClient>();

        client.Uri.ShouldBe(new Uri(expected));
        client.SelectedModel.ShouldBe("qwen3:8b");
    }

    [Fact]
    public void OpenAI_compatible_endpoints_need_a_key()
    {
        var options = new LlmOptions { Provider = LlmProvider.OpenAICompatible, Model = "gpt-test", Endpoint = "http://localhost:1234/v1" };

        Should.Throw<InvalidOperationException>(() => Factory(options).Create(null, null)).Message.ShouldContain("OPENAI_API_KEY");
        using var fromEnvironment = Factory(options, name => name == "OPENAI_API_KEY" ? "sk-env" : null).Create(null, null).ShouldBeOfType<ChatClientLlmClient>();
        using var fromUser = Factory(options).Create("sk-user", null).ShouldBeOfType<ChatClientLlmClient>();
        fromUser.Info.Provider.ShouldBe("OpenAICompatible");
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("0", true)]
    [InlineData("1", false)]
    public void Real_clients_are_refused_in_CI_unless_explicitly_allowed(string? optIn, bool refused)
    {
        string? Environment(string name) => name switch
        {
            "CI" => "true",
            RealLlmGuard.OptInVariable => optIn,
            _ => null,
        };

        var create = () => Factory(new LlmOptions { Provider = LlmProvider.Ollama }, Environment).Create(null, null);

        if (refused || optIn is null)
        {
            Should.Throw<InvalidOperationException>(create).Message.ShouldContain("disabled in CI");
        }
        else
        {
            create().ShouldNotBeNull();
        }

        Should.NotThrow(() => RealLlmGuard.EnsureAllowed(OutsideCi));
    }

    [Fact]
    public async Task The_chat_client_adapter_sends_the_schema_and_reports_the_model_and_usage()
    {
        var chat = new RecordingChatClient(new ChatResponse(new ChatMessage(ChatRole.Assistant, Answer))
        {
            ModelId = "served-model",
            Usage = new UsageDetails { InputTokenCount = 12, OutputTokenCount = 3 },
        });
        using var client = new ChatClientLlmClient(new LlmProviderInfo("Ollama", "requested", 0, 0), chat);

        var completion = await client.CompleteJsonAsync(Request, Token);

        completion.ShouldBe(new LlmCompletion(Answer, "served-model", 12, 3));
        chat.Messages.Select(message => message.Role).ShouldBe([ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.User]);
        chat.Options!.MaxOutputTokens.ShouldBe(LlmSuggestionService.MaxOutputTokens);
        chat.Options.ResponseFormat.ShouldBeOfType<ChatResponseFormatJson>().Schema.ShouldNotBeNull();
    }

    [Fact]
    public async Task The_chat_client_adapter_falls_back_to_the_requested_model_when_none_is_reported()
    {
        using var client = new ChatClientLlmClient(new LlmProviderInfo("Ollama", "requested", 0, 0), new RecordingChatClient(new ChatResponse(new ChatMessage(ChatRole.Assistant, Answer))));

        var completion = await client.CompleteJsonAsync(Request, Token);

        (completion.ServedModel, completion.InputTokens, completion.OutputTokens).ShouldBe(("requested", 0L, 0L));
    }

    [Fact]
    public async Task The_Claude_adapter_requests_structured_output_with_effort_and_server_side_fallback()
    {
        using var handler = new StubHandler(Response("claude-sonnet-5-5", "end_turn", $"[{{\"type\":\"text\",\"text\":{JsonSerializer.Serialize(Answer)}}}]"));
        using var http = new HttpClient(handler);
        var client = new AnthropicLlmClient(new LlmProviderInfo("Anthropic", "claude-opus-5-5", 4m, 20m), "medium", "sk-test", http);

        var completion = await client.CompleteJsonAsync(Request, Token);

        completion.ShouldBe(new LlmCompletion(Answer, "claude-sonnet-5-5", 120, 30));
        var body = JsonNode.Parse(handler.Body!)!;
        body["model"]!.GetValue<string>().ShouldBe("claude-opus-5-5");
        body["max_tokens"]!.GetValue<int>().ShouldBe(LlmSuggestionService.MaxOutputTokens);
        body["system"]!.GetValue<string>().ShouldBe("System prompt.");
        body["messages"]!.AsArray().Select(message => message!["role"]!.GetValue<string>()).ShouldBe(["user", "assistant", "user"]);
        body["output_config"]!["effort"]!.GetValue<string>().ShouldBe("medium");
        body["output_config"]!["format"]!["type"]!.GetValue<string>().ShouldBe("json_schema");
        body["output_config"]!["format"]!["schema"]!["required"]!.AsArray().Count.ShouldBe(5);
        body["fallbacks"].ShouldNotBeNull();
        handler.Headers.ShouldContain(header => header.Key == "anthropic-beta" && header.Value.Contains("server-side-fallback"));
        handler.Headers.Single(header => header.Key == "Authorization").Value.ShouldBe("Bearer sk-test");
    }

    [Fact]
    public async Task The_Claude_adapter_reports_a_refusal_instead_of_text()
    {
        using var handler = new StubHandler(Response("claude-opus-5-5", "refusal", "[]"));
        using var http = new HttpClient(handler);
        var client = new AnthropicLlmClient(new LlmProviderInfo("Anthropic", "claude-opus-5-5", 4m, 20m), "high", "sk-test", http);

        var completion = await client.CompleteJsonAsync(Request, Token);

        completion.Json.ShouldBeEmpty();
        completion.Refusal.ShouldNotBeNull();
        JsonNode.Parse(handler.Body!)!["output_config"]!["effort"]!.GetValue<string>().ShouldBe("high");
    }

    private static string Response(string model, string stopReason, string content) => new JsonObject
    {
        ["id"] = "msg_test",
        ["type"] = "message",
        ["role"] = "assistant",
        ["model"] = model,
        ["content"] = JsonNode.Parse(content),
        ["stop_reason"] = stopReason,
        ["stop_sequence"] = null,
        ["usage"] = new JsonObject { ["input_tokens"] = 120, ["output_tokens"] = 30 },
    }.ToJsonString();

    private static LlmClientFactory Factory(LlmOptions options, Func<string, string?>? environment = null) =>
        new(Options.Create(options)) { ReadEnvironment = environment ?? OutsideCi };

    private sealed class RecordingChatClient(ChatResponse response) : IChatClient
    {
        public List<ChatMessage> Messages { get; } = [];

        public ChatOptions? Options { get; private set; }

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Messages.AddRange(messages);
            Options = options;
            return Task.FromResult(response);
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
            // Nothing to release.
        }
    }

    private sealed class StubHandler(string response) : HttpMessageHandler
    {
        public string? Body { get; private set; }

        public List<KeyValuePair<string, string>> Headers { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Headers.AddRange(request.Headers.SelectMany(header => header.Value.Select(value => new KeyValuePair<string, string>(header.Key, value))));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response, Encoding.UTF8, "application/json") };
        }
    }
}
