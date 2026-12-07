using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Ontology;
using VDS.RDF;

namespace TablesToMeaning.Infrastructure.Semantics;

/// <summary>
/// An OWL 2 RL subset (12 rules, see <see cref="InferenceRules"/>) over an indexed in-memory triple set. Rules run in
/// rounds over the ontology, the asserted triples and earlier inferences until a round adds nothing, or until the
/// capacity is used up. Every inference keeps its rule, parameters and premises; each premise knows whether it was
/// asserted, part of the ontology or inferred. Rules run as plain C#: dotNetRdf's in-memory SPARQL engine needed more
/// than ten minutes on Chinook. Each rule's readable SPARQL definition is in <c>Rules/{id}.rq</c>
/// (<see cref="SparqlRuleCatalog"/>); tests check that both give the same conclusions on small graphs.
/// </summary>
internal sealed class RuleReasoner : IReasoner
{
    private const string SubPropertyOf = RdfVocabulary.Rdfs + "subPropertyOf";
    private const string SubClassOf = RdfVocabulary.Rdfs + "subClassOf";
    private const string Domain = RdfVocabulary.Rdfs + "domain";
    private const string Range = RdfVocabulary.Rdfs + "range";
    private const string InverseOf = RdfVocabulary.Owl + "inverseOf";
    private const string TransitiveProperty = RdfVocabulary.Owl + "TransitiveProperty";
    private const string SymmetricProperty = RdfVocabulary.Owl + "SymmetricProperty";
    private const string OnProperty = RdfVocabulary.Owl + "onProperty";
    private const string HasValue = RdfVocabulary.Owl + "hasValue";

    public int CountOntologyTriples(OntologyModel ontology) => TurtleOntologyProjector.BuildGraph(ontology).Triples.Count;

    /// <summary>Applies one rule once (no fixed point) and returns its new conclusions; for the equivalence tests.</summary>
    /// <param name="ruleId">The rule.</param>
    /// <param name="ontology">The ontology.</param>
    /// <param name="triples">The data (asserted and earlier inferred triples).</param>
    /// <returns>Conclusions not yet in the graph.</returns>
    internal static IReadOnlyList<GraphTriple> ApplyOnce(string ruleId, OntologyModel ontology, IReadOnlyList<GraphTriple> triples)
    {
        var ontologyTriples = TurtleOntologyProjector.BuildGraph(ontology).Triples.Select(ToGraphTriple).OfType<GraphTriple>().ToList();
        var store = new TripleIndex();
        ontologyTriples.ForEach(store.Add);
        foreach (var triple in triples)
        {
            store.Add(triple);
        }

        var context = new RuleContext(store, ontologyTriples.Select(triple => triple.Id).ToHashSet(StringComparer.Ordinal), ValueClasses(ontology));
        return [.. context.RunRound(1, ruleId).Select(inference => inference.Triple)];
    }

    public Task<ReasoningResult> ReasonAsync(OntologyModel ontology, IReadOnlyList<GraphTriple> asserted, long capacity, CancellationToken cancellationToken)
    {
        var ontologyTriples = TurtleOntologyProjector.BuildGraph(ontology).Triples.Select(ToGraphTriple).OfType<GraphTriple>().ToList();
        var store = new TripleIndex();
        ontologyTriples.ForEach(store.Add);
        foreach (var triple in asserted)
        {
            store.Add(triple);
        }

        var context = new RuleContext(store, ontologyTriples.Select(triple => triple.Id).ToHashSet(StringComparer.Ordinal), ValueClasses(ontology));
        var round = 0;
        var truncated = false;
        while (!truncated)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var found = context.RunRound(round + 1);
            if (found.Count == 0)
            {
                break;
            }

            round++;
            var room = (int)Math.Clamp(capacity - context.Inferred.Count, 0, int.MaxValue);
            truncated = found.Count > room;
            foreach (var inference in found.Take(room))
            {
                context.Accept(inference);
            }
        }

        return Task.FromResult(new ReasoningResult([.. context.Inferred.Values], round, truncated));
    }

    private static List<(string Class, string Property, string Value)> ValueClasses(OntologyModel ontology) =>
        [.. (ontology.ValueClasses ?? []).Select(valueClass => (ontology.BaseIri + valueClass.Id, ontology.BaseIri + valueClass.PropertyId, valueClass.ValueIri))];

    /// <summary>Converts a dotNetRdf triple; null when it involves a blank node (restriction internals).</summary>
    private static GraphTriple? ToGraphTriple(Triple triple) =>
        triple is { Subject: IUriNode subject, Predicate: IUriNode predicate } && Term(triple.Object) is { } value
            ? new GraphTriple(subject.Uri.OriginalString, predicate.Uri.OriginalString, value)
            : null;

    private static GraphTerm? Term(INode node) => node switch
    {
        IUriNode uri => GraphTerm.Iri(uri.Uri.OriginalString),
        ILiteralNode literal => GraphTerm.Literal(literal.Value, literal.DataType?.OriginalString ?? RdfVocabulary.XsdString),
        _ => null,
    };

    /// <summary>Triples indexed by predicate, by subject and predicate, and by class for <c>rdf:type</c>.</summary>
    private sealed class TripleIndex
    {
        private static readonly IReadOnlyList<GraphTriple> None = [];
        private readonly HashSet<GraphTriple> _all = [];
        private readonly Dictionary<string, List<GraphTriple>> _byPredicate = new(StringComparer.Ordinal);
        private readonly Dictionary<(string Subject, string Predicate), List<GraphTriple>> _bySubjectPredicate = [];
        private readonly Dictionary<string, List<string>> _members = new(StringComparer.Ordinal);

        public void Add(GraphTriple triple)
        {
            if (!_all.Add(triple))
            {
                return;
            }

            Append(_byPredicate, triple.Predicate, triple);
            Append(_bySubjectPredicate, (triple.Subject, triple.Predicate), triple);
            if (triple.Predicate == RdfVocabulary.Type && triple.Value.IsIri)
            {
                Append(_members, triple.Value.Value, triple.Subject);
            }
        }

        public bool Contains(string subject, string predicate, GraphTerm value) => _all.Contains(new GraphTriple(subject, predicate, value));

        public IReadOnlyList<GraphTriple> WithPredicate(string predicate) => _byPredicate.GetValueOrDefault(predicate) ?? None;

        public IReadOnlyList<GraphTriple> From(string subject, string predicate) => _bySubjectPredicate.GetValueOrDefault((subject, predicate)) ?? None;

        public List<string> MembersOf(string classIri) => _members.GetValueOrDefault(classIri) ?? [];

        private static void Append<TKey, TValue>(Dictionary<TKey, List<TValue>> index, TKey key, TValue value)
            where TKey : notnull
        {
            if (!index.TryGetValue(key, out var list))
            {
                index[key] = list = [];
            }

            list.Add(value);
        }
    }

    /// <summary>One reasoning run: the rules, what was inferred, and where premises come from.</summary>
    private sealed class RuleContext(TripleIndex store, HashSet<string> ontologyIds, List<(string Class, string Property, string Value)> valueClasses)
    {
        private Dictionary<string, InferredTriple> _found = new(StringComparer.Ordinal);
        private Dictionary<string, Action>? _rules;
        private int _round;

        public Dictionary<string, InferredTriple> Inferred { get; } = new(StringComparer.Ordinal);

        /// <summary>Runs every rule (or only <paramref name="onlyRule"/>) once over the current graph.</summary>
        public List<InferredTriple> RunRound(int round, string? onlyRule = null)
        {
            _round = round;
            _found = new Dictionary<string, InferredTriple>(StringComparer.Ordinal);
            foreach (var rule in InferenceRules.All.Where(rule => onlyRule is null || rule == onlyRule))
            {
                Rule(rule)();
            }

            return [.. _found.Values];
        }

        private Action Rule(string id)
        {
            _rules ??= new Dictionary<string, Action>(StringComparer.Ordinal)
            {
                [InferenceRules.SubPropertyOfTransitive] = () => SchemaTransitivity(InferenceRules.SubPropertyOfTransitive, SubPropertyOf, "subProperty", "property"),
                [InferenceRules.SubClassOfTransitive] = () => SchemaTransitivity(InferenceRules.SubClassOfTransitive, SubClassOf, "subClass", "class"),
                [InferenceRules.SubPropertyOf] = SubProperties,
                [InferenceRules.SubClassOf] = SubClasses,
                [InferenceRules.Domain] = Domains,
                [InferenceRules.Range] = Ranges,
                [InferenceRules.InverseOf] = () => Inverses(forward: true),
                [InferenceRules.InverseOfBackward] = () => Inverses(forward: false),
                [InferenceRules.Transitive] = TransitiveLinks,
                [InferenceRules.Symmetric] = SymmetricLinks,
                [InferenceRules.HasValueMember] = HasValueMembers,
                [InferenceRules.HasValueClass] = HasValueClasses,
            };
            return _rules[id];
        }

        public void Accept(InferredTriple inference)
        {
            Inferred[inference.Id] = inference;
            store.Add(inference.Triple);
        }

        /// <summary>scm-spo / scm-sco: (a ⊑ b), (b ⊑ c) ⇒ (a ⊑ c).</summary>
        private void SchemaTransitivity(string rule, string predicate, string lowerName, string upperName)
        {
            foreach (var first in store.WithPredicate(predicate).Where(triple => triple.Value.IsIri && triple.Subject != triple.Value.Value))
            {
                foreach (var second in store.From(first.Value.Value, predicate).Where(triple => triple.Value.IsIri && triple.Value.Value != first.Subject))
                {
                    Infer(rule, new GraphTriple(first.Subject, predicate, second.Value), [first, second], (lowerName, first.Subject), (upperName, second.Value.Value));
                }
            }
        }

        /// <summary>prp-spo1: (p ⊑ q), (s p o) ⇒ (s q o).</summary>
        private void SubProperties()
        {
            foreach (var axiom in store.WithPredicate(SubPropertyOf).Where(triple => triple.Value.IsIri && triple.Subject != triple.Value.Value))
            {
                foreach (var triple in store.WithPredicate(axiom.Subject))
                {
                    Infer(InferenceRules.SubPropertyOf, new GraphTriple(triple.Subject, axiom.Value.Value, triple.Value), [triple, axiom], ("subProperty", axiom.Subject), ("property", axiom.Value.Value));
                }
            }
        }

        /// <summary>cax-sco: (c ⊑ d), (x a c) ⇒ (x a d).</summary>
        private void SubClasses()
        {
            foreach (var axiom in store.WithPredicate(SubClassOf).Where(triple => triple.Value.IsIri && triple.Subject != triple.Value.Value))
            {
                foreach (var member in store.MembersOf(axiom.Subject))
                {
                    var typed = new GraphTriple(member, RdfVocabulary.Type, GraphTerm.Iri(axiom.Subject));
                    Infer(InferenceRules.SubClassOf, new GraphTriple(member, RdfVocabulary.Type, axiom.Value), [typed, axiom], ("subClass", axiom.Subject), ("class", axiom.Value.Value));
                }
            }
        }

        /// <summary>prp-dom: (p domain c), (x p y) ⇒ (x a c).</summary>
        private void Domains()
        {
            foreach (var axiom in store.WithPredicate(Domain).Where(triple => triple.Value.IsIri))
            {
                foreach (var triple in store.WithPredicate(axiom.Subject))
                {
                    Infer(InferenceRules.Domain, new GraphTriple(triple.Subject, RdfVocabulary.Type, axiom.Value), [triple, axiom], ("property", axiom.Subject), ("class", axiom.Value.Value));
                }
            }
        }

        /// <summary>prp-rng: (p range c), (x p y), y an IRI ⇒ (y a c).</summary>
        private void Ranges()
        {
            foreach (var axiom in store.WithPredicate(Range).Where(triple => triple.Value.IsIri))
            {
                foreach (var triple in store.WithPredicate(axiom.Subject).Where(triple => triple.Value.IsIri))
                {
                    Infer(InferenceRules.Range, new GraphTriple(triple.Value.Value, RdfVocabulary.Type, axiom.Value), [triple, axiom], ("property", axiom.Subject), ("class", axiom.Value.Value));
                }
            }
        }

        /// <summary>prp-inv1 / prp-inv2: (q inverseOf p), (x p y) ⇒ (y q x), and (x q y) ⇒ (y p x).</summary>
        private void Inverses(bool forward)
        {
            foreach (var axiom in store.WithPredicate(InverseOf).Where(triple => triple.Value.IsIri))
            {
                var (inverse, property) = (axiom.Subject, axiom.Value.Value);
                var (matched, concluded, rule) = forward ? (property, inverse, InferenceRules.InverseOf) : (inverse, property, InferenceRules.InverseOfBackward);
                foreach (var triple in store.WithPredicate(matched).Where(triple => triple.Value.IsIri))
                {
                    Infer(rule, new GraphTriple(triple.Value.Value, concluded, GraphTerm.Iri(triple.Subject)), [triple, axiom], ("property", matched), ("inverse", concluded));
                }
            }
        }

        /// <summary>prp-trp: (x p y), (y p z) ⇒ (x p z), without links of an individual to itself.</summary>
        private void TransitiveLinks()
        {
            foreach (var property in store.MembersOf(TransitiveProperty))
            {
                var axiom = new GraphTriple(property, RdfVocabulary.Type, GraphTerm.Iri(TransitiveProperty));
                foreach (var first in store.WithPredicate(property).Where(triple => triple.Value.IsIri))
                {
                    foreach (var second in store.From(first.Value.Value, property).Where(triple => triple.Value.IsIri && triple.Value.Value != first.Subject))
                    {
                        Infer(InferenceRules.Transitive, new GraphTriple(first.Subject, property, second.Value), [first, second, axiom], ("property", property));
                    }
                }
            }
        }

        /// <summary>prp-symp: (x p y) ⇒ (y p x).</summary>
        private void SymmetricLinks()
        {
            foreach (var property in store.MembersOf(SymmetricProperty))
            {
                var axiom = new GraphTriple(property, RdfVocabulary.Type, GraphTerm.Iri(SymmetricProperty));
                foreach (var triple in store.WithPredicate(property).Where(triple => triple.Value.IsIri))
                {
                    Infer(InferenceRules.Symmetric, new GraphTriple(triple.Value.Value, property, GraphTerm.Iri(triple.Subject)), [triple, axiom], ("property", property));
                }
            }
        }

        /// <summary>cls-hv1: members of a class defined as "p has value v" have the value.</summary>
        private void HasValueMembers()
        {
            foreach (var (classIri, property, value) in valueClasses)
            {
                foreach (var member in store.MembersOf(classIri))
                {
                    var typed = new GraphTriple(member, RdfVocabulary.Type, GraphTerm.Iri(classIri));
                    Infer(InferenceRules.HasValueMember, new GraphTriple(member, property, GraphTerm.Iri(value)), [typed, .. Definition(classIri, property, value)], ("class", classIri), ("property", property), ("value", value));
                }
            }
        }

        /// <summary>cls-hv2: things with the value are members of the class.</summary>
        private void HasValueClasses()
        {
            foreach (var (classIri, property, value) in valueClasses)
            {
                foreach (var triple in store.WithPredicate(property).Where(triple => triple.Value.IsIri && triple.Value.Value == value))
                {
                    Infer(InferenceRules.HasValueClass, new GraphTriple(triple.Subject, RdfVocabulary.Type, GraphTerm.Iri(classIri)), [triple, .. Definition(classIri, property, value)], ("class", classIri), ("property", property), ("value", value));
                }
            }
        }

        private static GraphTriple[] Definition(string classIri, string property, string value) =>
            [new(classIri, OnProperty, GraphTerm.Iri(property)), new(classIri, HasValue, GraphTerm.Iri(value))];

        private void Infer(string rule, GraphTriple conclusion, GraphTriple[] premises, params (string Name, string Value)[] parameters)
        {
            if (store.Contains(conclusion.Subject, conclusion.Predicate, conclusion.Value) || _found.ContainsKey(conclusion.Id))
            {
                return;
            }

            _found[conclusion.Id] = new InferredTriple(
                conclusion,
                rule,
                parameters.ToDictionary(parameter => parameter.Name, parameter => parameter.Value, StringComparer.Ordinal),
                [.. premises.Select(Premise)],
                _round);
        }

        private TriplePremise Premise(GraphTriple triple)
        {
            if (Inferred.TryGetValue(triple.Id, out var earlier))
            {
                return new TriplePremise(triple, TripleOrigin.Inferred, earlier.RuleId);
            }

            var isOntology = ontologyIds.Contains(triple.Id) || triple.Predicate is OnProperty or HasValue;
            return new TriplePremise(triple, isOntology ? TripleOrigin.Ontology : TripleOrigin.Asserted);
        }
    }
}
