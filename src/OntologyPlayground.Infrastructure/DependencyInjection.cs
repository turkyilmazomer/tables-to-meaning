using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OntologyPlayground.Application.Ports;
using OntologyPlayground.Infrastructure.Llm;
using OntologyPlayground.Infrastructure.Querying;
using OntologyPlayground.Infrastructure.Samples;
using OntologyPlayground.Infrastructure.Sessions;
using OntologyPlayground.Infrastructure.Sqlite;

namespace OntologyPlayground.Infrastructure;

/// <summary>Registers infrastructure adapters. Options are bound by the host.</summary>
public static class DependencyInjection
{
    /// <summary>Adds SQLite, session storage, sample catalog and background services.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<IngestOptions>();
        services.AddOptions<SessionStorageOptions>();
        services.AddOptions<SampleOptions>();

        services.AddSingleton<IDatabaseIngestor, SqliteDatabaseIngestor>();
        services.AddSingleton<ISchemaReader, SqliteSchemaReader>();
        services.AddSingleton<IProfiler, SqliteProfiler>();
        services.AddSingleton<IForeignKeyInferrer, NameAndCoverageForeignKeyInferrer>();

        services.AddSingleton<ISampleCatalog, FileSampleCatalog>();
        services.AddSingleton<IWalkthroughRepository, FileWalkthroughRepository>();
        services.AddSingleton<IPrecomputedSuggestions, PrecomputedSuggestionRepository>();
        services.AddSingleton<IQuestionCatalog, FileQuestionCatalog>();
        services.AddOptions<QueryQuotaSettings>();
        services.AddSingleton<IQueryQuota, InMemoryQueryQuota>();
        services.AddOptions<LlmOptions>();
        services.AddSingleton<ILlmClientFactory, LlmClientFactory>();
        services.AddSingleton<ISessionStore, FileSessionStore>();
        services.AddSingleton<ISessionEventFeed, InMemorySessionEventFeed>();
        services.AddSingleton<PipelineQueue>();
        services.AddSingleton<IPipelineScheduler>(provider => provider.GetRequiredService<PipelineQueue>());

        services.AddSingleton<ISqlGuardedExecutor, SqliteGuardedExecutor>();
        services.AddSingleton<IMaterializer, SqliteMaterializer>();
        services.AddSingleton<KnowledgeGraphQueue>();
        services.AddSingleton<IKnowledgeGraphScheduler>(provider => provider.GetRequiredService<KnowledgeGraphQueue>());

        services.AddHostedService<PipelineRunner>();
        services.AddHostedService<KnowledgeGraphRunner>();
        services.AddSingleton<SessionCleanupService>();
        services.AddHostedService(provider => provider.GetRequiredService<SessionCleanupService>());
        return services;
    }
}
