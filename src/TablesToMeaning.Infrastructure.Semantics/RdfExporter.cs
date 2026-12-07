using System.Globalization;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Ontology;
using VDS.RDF;
using VDS.RDF.Parsing;
using VDS.RDF.Writing;

namespace TablesToMeaning.Infrastructure.Semantics;

/// <summary>
/// Writes RDF in the export formats with dotNetRdf: Turtle (deterministic), pretty RDF/XML and JSON-LD. Without
/// provenance, the playground's provenance annotations and their declarations are left out, so the ontology is plain
/// OWL.
/// </summary>
internal sealed class RdfExporter : IRdfExporter
{
    public string Ontology(OntologyModel ontology, RdfFormat format, bool provenance)
    {
        var graph = TurtleOntologyProjector.BuildGraph(ontology);
        if (!provenance)
        {
            RemoveProvenance(graph);
        }

        return Write(graph, format);
    }

    public string Convert(string turtle, RdfFormat format)
    {
        if (format == RdfFormat.Turtle)
        {
            return turtle;
        }

        var graph = new Graph();
        new TurtleParser().Load(graph, new StringReader(turtle));
        return Write(graph, format);
    }

    private static void RemoveProvenance(Graph graph)
    {
        var predicates = TablesToMeaningVocabulary.AnnotationProperties.Select(iri => graph.CreateUriNode(UriFactory.Root.Create(iri))).ToHashSet();
        var doomed = graph.Triples.Where(triple => predicates.Contains(triple.Predicate) || predicates.Contains(triple.Subject)).ToList();
        graph.Retract(doomed);
    }

    private static string Write(IGraph graph, RdfFormat format)
    {
        if (format == RdfFormat.Turtle)
        {
            return TurtleText.Write(graph);
        }

        using var text = new Utf8StringWriter { NewLine = "\n" };
        if (format == RdfFormat.RdfXml)
        {
            new PrettyRdfXmlWriter { UseDtd = false }.Save(graph, text, leaveOpen: true);
        }
        else
        {
            var store = new TripleStore();
            store.Add(graph);
            new JsonLdWriter().Save(store, text, leaveOpen: true);
        }

        return text.ToString();
    }

    /// <summary>A string writer that declares UTF-8 (the encoding the export is sent in), so the RDF/XML declaration matches the bytes.</summary>
    private sealed class Utf8StringWriter() : System.IO.StringWriter(CultureInfo.InvariantCulture)
    {
        public override System.Text.Encoding Encoding { get; } = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    }
}
