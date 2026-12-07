using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TablesToMeaning.Application.Agent;
using TablesToMeaning.Application.Export;
using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Llm;
using TablesToMeaning.Application.Suggestions;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Querying;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.UseCases;

namespace TablesToMeaning.Application;

/// <summary>Registers application services.</summary>
public static class DependencyInjection
{
    /// <summary>Adds use cases and the ontology pipeline.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="settings">Pipeline settings.</param>
    /// <param name="policy">Suggestion policy per step (defaults to AI-first at 0.6).</param>
    /// <param name="knowledgeGraph">Knowledge graph limits (defaults to 200,000 triples).</param>
    /// <param name="guard">SQL guard limits (defaults to 2 seconds and 500 rows).</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddApplication(
        this IServiceCollection services,
        PipelineSettings settings,
        SuggestionPolicySettings? policy = null,
        KnowledgeGraphSettings? knowledgeGraph = null,
        SqlGuardSettings? guard = null)
    {
        services.AddSingleton(knowledgeGraph ?? KnowledgeGraphSettings.Default);
        services.AddSingleton(guard ?? SqlGuardSettings.Default);
        services.AddScoped<GuidedDataAccess>();
        services.AddScoped<KnowledgeGraphAdapters>();
        services.AddScoped<KnowledgeGraphService>();
        services.AddScoped<CheckMetric>();
        services.AddScoped<AddMetric>();
        services.AddScoped<GetKnowledgeGraph>();
        services.AddScoped<GetQualityReport>();
        services.AddScoped<GetInstances>();
        services.AddScoped<ExplainInference>();
        services.AddScoped<GetKnowledgeGraphArtifact>();
        services.AddSingleton(settings);
        services.AddSingleton(policy ?? SuggestionPolicySettings.Default);
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<PipelineAdapters>();
        services.AddScoped<OntologyPipeline>();
        services.AddScoped<ListSamples>();
        services.AddScoped<CreateSessionFromSample>();
        services.AddScoped<CreateSessionFromUpload>();
        services.AddScoped<ExportService>();
        services.AddScoped<GetSessionSchema>();
        services.AddScoped<GetSessionOntology>();
        services.AddScoped<StreamSessionEvents>();

        services.AddSingleton<ISuggestionEngine, DeterministicSuggestionEngine>();
        services.AddSingleton<SuggestionMerger>();
        services.AddSingleton<LlmSuggestionService>();
        services.AddScoped<GetLlmStatus>();
        services.AddScoped<PreviewLlmPayload>();
        services.AddScoped<GenerateLlmSuggestions>();
        services.AddScoped<RunAutoMode>();
        services.AddSingleton<SessionLocks>();
        services.AddScoped<GuidedSessionService>();
        services.AddScoped<GetSessionOverview>();
        services.AddScoped<GetStepItems>();
        services.AddScoped<SubmitDecision>();
        services.AddScoped<RevealSuggestion>();
        services.AddScoped<CompleteStep>();
        services.AddScoped<DismissImpactMark>();

        services.AddScoped<QuestionAnsweringService>();
        services.AddScoped<TraceResolver>();
        services.AddSingleton<GoldAnswers>();
        services.AddScoped<QueryServices>();
        services.AddScoped<QuerySessions>();
        services.AddScoped<ModelAnswers>();
        services.AddScoped<QueryService>();
        services.AddScoped<BreakItService>();
        services.AddScoped<ListQuestions>();
        services.AddScoped<AskQuestion>();
        services.AddScoped<RunBreakIt>();

        services.TryAddSingleton(new AgentSettings());
        services.AddSingleton<AgentContexts>();
        services.AddSingleton<AgentRateLimiter>();
        services.AddSingleton<AgentActivityFeed>();
        services.AddSingleton<Usage.UsageCounter>();
        services.TryAddSingleton(new Accounts.AccountSettings());
        services.AddScoped<Accounts.AccountPorts>();
        services.AddScoped<Accounts.AccountService>();
        services.AddSingleton<AgentRuntime>();
        services.AddScoped<AgentData>();
        services.AddScoped<AgentToolService>();
        return services;
    }
}
