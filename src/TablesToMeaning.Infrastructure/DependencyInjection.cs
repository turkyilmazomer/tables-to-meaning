using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Infrastructure.Llm;
using TablesToMeaning.Infrastructure.Querying;
using TablesToMeaning.Infrastructure.Samples;
using TablesToMeaning.Infrastructure.Sessions;
using TablesToMeaning.Infrastructure.Sqlite;

namespace TablesToMeaning.Infrastructure;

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
        services.AddSingleton<FileSessionStore>();
        services.AddSingleton<ISessionStore>(provider => provider.GetRequiredService<FileSessionStore>());
        services.AddSingleton<ISessionEventFeed, InMemorySessionEventFeed>();
        services.AddSingleton<PipelineQueue>();
        services.AddSingleton<IPipelineScheduler>(provider => provider.GetRequiredService<PipelineQueue>());

        services.AddSingleton<ISqlGuardedExecutor, SqliteGuardedExecutor>();
        services.AddSingleton<IMaterializer, SqliteMaterializer>();
        services.AddSingleton<KnowledgeGraphQueue>();
        services.AddSingleton<IKnowledgeGraphScheduler>(provider => provider.GetRequiredService<KnowledgeGraphQueue>());
        services.AddSingleton<FileKnowledgeGraphCache>();
        services.AddSingleton<IKnowledgeGraphCache>(provider => provider.GetRequiredService<FileKnowledgeGraphCache>());

        services.AddHostedService<PipelineRunner>();
        services.AddHostedService<KnowledgeGraphRunner>();
        services.AddSingleton<SampleAgentWorlds>();
        services.AddSingleton<IAgentSampleWorlds>(provider => provider.GetRequiredService<SampleAgentWorlds>());
        services.AddSingleton<IAgentConnectionStore, FileAgentConnectionStore>();
        services.AddSingleton<Accounts.DataPaths>();
        services.AddSingleton<IAccountStore, Accounts.SqliteAccountStore>();
        services.AddSingleton<IStorageCapacity, Email.DriveCapacity>();
        services.AddSingleton<IEmailSender>(provider =>
        {
            var options = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<Email.EmailOptions>>();
            if (!string.Equals(options.Value.Provider, "Resend", StringComparison.OrdinalIgnoreCase))
            {
                return ActivatorUtilities.CreateInstance<Email.LogEmailSender>(provider);
            }

            // One long-lived client; pooled connections are renewed so DNS changes are picked up.
            var http = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromSeconds(10) };
            return ActivatorUtilities.CreateInstance<Email.ResendEmailSender>(provider, http);
        });
        services.AddSingleton<IUsageStore, Usage.FileUsageStore>();
        services.AddHostedService<Usage.UsageFlusher>();
        services.AddHostedService<KnowledgeGraphWarmup>();
        services.AddSingleton<SessionCleanupService>();
        services.AddHostedService(provider => provider.GetRequiredService<SessionCleanupService>());
        return services;
    }
}
