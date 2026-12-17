using System.Collections.Concurrent;
using TablesToMeaning.Application.Agent;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Querying;
using TablesToMeaning.Domain.Interchange;

namespace TablesToMeaning.Application.Layers;

/// <summary>A layer's file.</summary>
/// <param name="Layer">The layer.</param>
/// <param name="FileName">File name.</param>
/// <param name="Text">The whole file.</param>
public sealed record LayerDocument(LayerKind Layer, string FileName, string Text);

/// <summary>One sample in every layer.</summary>
/// <param name="SampleId">The sample.</param>
/// <param name="Title">Its title.</param>
/// <param name="Elements">Every element of its ontology with what each layer keeps of it.</param>
/// <param name="Documents">The files, in layer order (NVIDIA reads the Ossie file).</param>
public sealed record LayersView(string SampleId, string Title, IReadOnlyList<LayerElement> Elements, IReadOnlyList<LayerDocument> Documents);

/// <summary>
/// Shows a bundled sample as the raw schema, the OWL ontology of its walkthrough, an Apache Ossie model and a Wren AI
/// manifest, side by side. No session, no model call; built once per sample, because the samples never change.
/// </summary>
public sealed class LayerService(IAgentSampleWorlds worlds, IRdfExporter rdf, ISemanticModelWriter semanticModels)
{
    private readonly ConcurrentDictionary<string, LayersView> _views = new(StringComparer.Ordinal);

    /// <summary>Gets a sample's layers.</summary>
    /// <param name="sampleId">The sample.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The view, or null for an unknown sample.</returns>
    public async Task<LayersView?> GetAsync(string sampleId, CancellationToken cancellationToken)
    {
        if (_views.TryGetValue(sampleId, out var view))
        {
            return view;
        }

        return await worlds.GetAsync(sampleId, cancellationToken) is { } sample
            ? _views.GetOrAdd(sampleId, id => Build(id, sample))
            : null;
    }

    private LayersView Build(string sampleId, AgentWorld sample)
    {
        var world = sample.World;
        var ossie = OssieBuilder.Build(world.Schema, sample.Profiles, world.State, world.Ontology, sampleId);
        var manifest = MdlBuilder.Build(world.Schema, world.State, world.Ontology, sampleId);
        return new LayersView(
            sampleId,
            sample.Title,
            LayerComparison.Build(world.Schema, world.Ontology, ossie, manifest),
            [
                new LayerDocument(LayerKind.Schema, $"{sampleId}.sql", SchemaDdl.Write(world.Schema)),
                new LayerDocument(LayerKind.Owl, $"{sampleId}.ttl", rdf.Ontology(world.Ontology, RdfFormat.Turtle, provenance: false)),
                new LayerDocument(LayerKind.Ossie, $"{sampleId}.ossie.yaml", semanticModels.ToOssieYaml(ossie)),
                new LayerDocument(LayerKind.Wren, $"{sampleId}.mdl.json", semanticModels.ToMdlJson(manifest)),
            ]);
    }
}
