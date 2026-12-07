using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Mapping;
using TablesToMeaning.Domain.Shapes;
using VDS.RDF;

namespace TablesToMeaning.Infrastructure.Semantics;

/// <summary>Writes the mapping model as W3C R2RML in Turtle.</summary>
internal sealed class R2rmlWriter : IMappingGenerator
{
    private const string Rr = "http://www.w3.org/ns/r2rml#";

    public string ToTurtle(MappingModel mapping) => TurtleText.Write(BuildGraph(mapping));

    internal static Graph BuildGraph(MappingModel mapping)
    {
        var graph = new Graph();
        graph.NamespaceMap.AddNamespace("rr", new Uri(Rr));
        graph.NamespaceMap.AddNamespace("xsd", new Uri(RdfVocabulary.Xsd));
        graph.NamespaceMap.AddNamespace("skos", new Uri(RdfVocabulary.Skos));
        graph.NamespaceMap.AddNamespace(string.Empty, new Uri(mapping.BaseIri));
        graph.NamespaceMap.AddNamespace("map", new Uri(mapping.MappingNamespace));
        var writer = new Writer(graph, mapping);
        foreach (var map in mapping.TriplesMaps)
        {
            writer.Add(map);
        }

        return graph;
    }

    private sealed class Writer(Graph graph, MappingModel mapping)
    {
        public void Add(TriplesMap map)
        {
            var subject = Uri(mapping.MappingNamespace + map.Id);
            Assert(subject, Uri(RdfVocabulary.Type), Uri(Rr + "TriplesMap"));

            var logicalTable = graph.CreateBlankNode();
            Assert(subject, Uri(Rr + "logicalTable"), logicalTable);
            Assert(logicalTable, Uri(map.IsView ? Rr + "sqlQuery" : Rr + "tableName"), Text(map.IsView ? map.Sql : $"\"{map.Table}\""));

            var subjectMap = graph.CreateBlankNode();
            Assert(subject, Uri(Rr + "subjectMap"), subjectMap);
            Assert(subjectMap, Uri(Rr + "template"), Text(map.Subject.ToR2rml(mapping.DataNamespace)));
            if (map.ClassIri is { } classIri)
            {
                Assert(subjectMap, Uri(Rr + "class"), Uri(classIri));
            }

            foreach (var objectMap in map.PredicateObjects)
            {
                var predicateObject = graph.CreateBlankNode();
                Assert(subject, Uri(Rr + "predicateObjectMap"), predicateObject);
                Assert(predicateObject, Uri(Rr + "predicate"), Uri(objectMap.PredicateIri));
                AddObject(predicateObject, objectMap);
            }
        }

        private void AddObject(INode predicateObject, PredicateObjectMap objectMap)
        {
            if (objectMap.Kind == ObjectMapKind.Constant)
            {
                Assert(predicateObject, Uri(Rr + "object"), Uri(objectMap.Constant!));
                return;
            }

            var node = graph.CreateBlankNode();
            Assert(predicateObject, Uri(Rr + "objectMap"), node);
            if (objectMap.Kind == ObjectMapKind.Template)
            {
                Assert(node, Uri(Rr + "template"), Text(objectMap.Template!.ToR2rml(mapping.DataNamespace)));
                Assert(node, Uri(Rr + "termType"), Uri(Rr + "IRI"));
                return;
            }

            Assert(node, Uri(Rr + "column"), Text($"\"{objectMap.Column}\""));
            if (objectMap.Datatype is { } datatype)
            {
                Assert(node, Uri(Rr + "datatype"), Uri(RdfVocabulary.Xsd + ShapeBuilder.XsdLocalName(datatype)));
            }
        }

        private INode Uri(string iri) => graph.CreateUriNode(UriFactory.Root.Create(iri));

        private INode Text(string value) => graph.CreateLiteralNode(value);

        private void Assert(INode subject, INode predicate, INode value) => graph.Assert(new Triple(subject, predicate, value));
    }
}
