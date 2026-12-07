using Microsoft.Extensions.DependencyInjection;
using TablesToMeaning.Application.Ports;

namespace TablesToMeaning.Infrastructure.Semantics;

/// <summary>Registers RDF adapters.</summary>
public static class DependencyInjection
{
    /// <summary>Adds the Turtle ontology projector, the R2RML and SHACL writers, the rule reasoner and the SHACL validator.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddSemantics(this IServiceCollection services)
    {
        services.AddSingleton<IOntologyProjector, TurtleOntologyProjector>();
        services.AddSingleton<IMappingGenerator, R2rmlWriter>();
        services.AddSingleton<IShapeGenerator, ShaclWriter>();
        services.AddSingleton<IReasoner, RuleReasoner>();
        services.AddSingleton<IShaclValidator, ShaclValidator>();
        services.AddSingleton<IRuleCatalog, SparqlRuleCatalog>();
        services.AddSingleton<IRdfExporter, RdfExporter>();
        return services;
    }
}
