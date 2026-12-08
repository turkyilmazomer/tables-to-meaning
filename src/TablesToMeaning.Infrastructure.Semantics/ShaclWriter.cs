using System.Globalization;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Shapes;
using VDS.RDF;

namespace TablesToMeaning.Infrastructure.Semantics;

/// <summary>
/// Writes the shapes model as SHACL in Turtle. Every constraint is its own property shape carrying its severity,
/// its source (<c>ttm:constraintSource</c>), whether it was inferred from the data, and an id the quality report traces
/// findings back to.
/// </summary>
internal sealed class ShaclWriter : IShapeGenerator
{
    internal const string Sh = "http://www.w3.org/ns/shacl#";

    public string ToTurtle(ShapeModel shapes) => TurtleText.Write(BuildGraph(shapes));

    internal static Graph BuildGraph(ShapeModel shapes)
    {
        var graph = new Graph();
        graph.NamespaceMap.AddNamespace("sh", new Uri(Sh));
        graph.NamespaceMap.AddNamespace("xsd", new Uri(RdfVocabulary.Xsd));
        graph.NamespaceMap.AddNamespace("skos", new Uri(RdfVocabulary.Skos));
        graph.NamespaceMap.AddNamespace(TablesToMeaningVocabulary.Prefix, new Uri(TablesToMeaningVocabulary.Namespace));
        graph.NamespaceMap.AddNamespace("shape", new Uri(shapes.Namespace));
        var writer = new Writer(graph, shapes.Namespace);
        foreach (var shape in shapes.NodeShapes)
        {
            writer.Add(shape);
        }

        return graph;
    }

    private sealed class Writer(Graph graph, string shapesNamespace)
    {
        public void Add(NodeShape shape)
        {
            var subject = Uri(shapesNamespace + shape.Id);
            Assert(subject, Uri(RdfVocabulary.Type), Uri(Sh + "NodeShape"));
            if (shape.TargetClassIri is { } targetClass)
            {
                Assert(subject, Uri(Sh + "targetClass"), Uri(targetClass));
            }

            if (shape.TargetSubjectsOfIri is { } targetSubjects)
            {
                Assert(subject, Uri(Sh + "targetSubjectsOf"), Uri(targetSubjects));
            }

            foreach (var constraint in shape.Constraints)
            {
                var property = Uri(shapesNamespace + constraint.Id);
                Assert(subject, Uri(Sh + "property"), property);
                AddConstraint(property, constraint);
            }
        }

        private void AddConstraint(INode property, PropertyConstraint constraint)
        {
            Assert(property, Uri(Sh + "path"), Uri(constraint.PathIri));
            Assert(property, Uri(Sh + "severity"), Uri(Sh + constraint.Severity));
            Assert(property, Uri(TablesToMeaningVocabulary.ConstraintId), Text(constraint.Id));
            Assert(property, Uri(TablesToMeaningVocabulary.ConstraintSource), Text(constraint.Source.ToString()));
            if (constraint.InferredFromData)
            {
                Assert(property, Uri(TablesToMeaningVocabulary.InferredFromData), Typed("true", "boolean"));
            }

            Optional(property, "minCount", constraint.MinCount, value => Typed(value.ToString(CultureInfo.InvariantCulture), "integer"));
            Optional(property, "maxCount", constraint.MaxCount, value => Typed(value.ToString(CultureInfo.InvariantCulture), "integer"));
            Optional(property, "minInclusive", constraint.MinInclusive, value => Typed(value.ToString(CultureInfo.InvariantCulture), "decimal"));
            if (constraint.DatatypeIri is { } datatype)
            {
                Assert(property, Uri(Sh + "datatype"), Uri(datatype));
            }

            if (constraint.ClassIri is { } classIri)
            {
                Assert(property, Uri(Sh + "class"), Uri(classIri));
            }

            if (constraint.SchemeIri is { } scheme)
            {
                AddInScheme(property, scheme);
            }

            if (constraint.Pattern is { } pattern)
            {
                Assert(property, Uri(Sh + "pattern"), Text(pattern));
            }

            if (constraint.Source == ConstraintSource.Unique)
            {
                AddUnique(property, constraint.PathIri);
            }
        }

        /// <summary>The value must be a concept of the given scheme: <c>sh:node [ sh:property [ sh:path skos:inScheme; sh:hasValue scheme ] ]</c>.</summary>
        private void AddInScheme(INode property, string scheme)
        {
            var node = graph.CreateBlankNode();
            var inScheme = graph.CreateBlankNode();
            Assert(property, Uri(Sh + "node"), node);
            Assert(node, Uri(RdfVocabulary.Type), Uri(Sh + "NodeShape"));
            Assert(node, Uri(Sh + "property"), inScheme);
            Assert(inScheme, Uri(Sh + "path"), Uri(RdfVocabulary.SkosInScheme));
            Assert(inScheme, Uri(Sh + "hasValue"), Uri(scheme));
        }

        /// <summary>A SPARQL-based constraint: no other individual has the same value.</summary>
        private void AddUnique(INode property, string path)
        {
            var sparql = graph.CreateBlankNode();
            Assert(property, Uri(Sh + "sparql"), sparql);
            Assert(sparql, Uri(RdfVocabulary.Type), Uri(Sh + "SPARQLConstraint"));
            Assert(sparql, Uri(Sh + "select"), Text($"SELECT $this ?value WHERE {{ $this <{path}> ?value . ?other <{path}> ?value . FILTER (?other != $this) }}"));
        }

        private void Optional<T>(INode property, string name, T? value, Func<T, INode> literal)
            where T : struct
        {
            if (value is { } present)
            {
                Assert(property, Uri(Sh + name), literal(present));
            }
        }

        private INode Uri(string iri) => graph.CreateUriNode(UriFactory.Root.Create(iri));

        private INode Text(string value) => graph.CreateLiteralNode(value);

        private INode Typed(string value, string xsdLocalName) => graph.CreateLiteralNode(value, UriFactory.Root.Create(RdfVocabulary.Xsd + xsdLocalName));

        private void Assert(INode subject, INode predicate, INode value) => graph.Assert(new Triple(subject, predicate, value));
    }
}
