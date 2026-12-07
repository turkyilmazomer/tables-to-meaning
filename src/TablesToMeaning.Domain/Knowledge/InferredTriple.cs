namespace TablesToMeaning.Domain.Knowledge;

/// <summary>Where a triple of the knowledge graph comes from.</summary>
public enum TripleOrigin
{
    /// <summary>Materialized from a database row through the R2RML mapping.</summary>
    Asserted,

    /// <summary>Part of the ontology (classes, properties, characteristics) built from the guided decisions.</summary>
    Ontology,

    /// <summary>Inferred by a reasoning rule.</summary>
    Inferred,
}

/// <summary>A premise of an inference.</summary>
/// <param name="Triple">The triple.</param>
/// <param name="Origin">Where it comes from.</param>
/// <param name="RuleId">The rule that inferred it (inferred premises only).</param>
public sealed record TriplePremise(GraphTriple Triple, TripleOrigin Origin, string? RuleId = null)
{
    /// <summary>Gets the triple identifier.</summary>
    public string Id => Triple.Id;
}

/// <summary>A triple the reasoner inferred, with the rule and the premises that produced it.</summary>
/// <param name="Triple">The inferred triple.</param>
/// <param name="RuleId">The rule (OWL 2 RL name, for example <c>prp-trp</c>).</param>
/// <param name="Parameters">Rule parameters for the explanation (for example <c>property</c>).</param>
/// <param name="Premises">The triples the rule matched.</param>
/// <param name="Round">The reasoning round (1-based).</param>
public sealed record InferredTriple(
    GraphTriple Triple,
    string RuleId,
    IReadOnlyDictionary<string, string> Parameters,
    IReadOnlyList<TriplePremise> Premises,
    int Round)
{
    /// <summary>Gets the triple identifier.</summary>
    public string Id => Triple.Id;
}

/// <summary>Identifiers of the reasoning rules (OWL 2 RL names); explanations come from the UI resources.</summary>
public static class InferenceRules
{
    /// <summary><c>rdfs:subPropertyOf</c> applied to data.</summary>
    public const string SubPropertyOf = "prp-spo1";

    /// <summary><c>rdfs:subPropertyOf</c> is transitive.</summary>
    public const string SubPropertyOfTransitive = "scm-spo";

    /// <summary><c>rdfs:subClassOf</c> applied to data.</summary>
    public const string SubClassOf = "cax-sco";

    /// <summary><c>rdfs:subClassOf</c> is transitive.</summary>
    public const string SubClassOfTransitive = "scm-sco";

    /// <summary><c>rdfs:domain</c>.</summary>
    public const string Domain = "prp-dom";

    /// <summary><c>rdfs:range</c>.</summary>
    public const string Range = "prp-rng";

    /// <summary><c>owl:inverseOf</c>, forward.</summary>
    public const string InverseOf = "prp-inv1";

    /// <summary><c>owl:inverseOf</c>, backward.</summary>
    public const string InverseOfBackward = "prp-inv2";

    /// <summary><c>owl:TransitiveProperty</c>.</summary>
    public const string Transitive = "prp-trp";

    /// <summary><c>owl:SymmetricProperty</c>.</summary>
    public const string Symmetric = "prp-symp";

    /// <summary><c>owl:hasValue</c>: members of the class have the value.</summary>
    public const string HasValueMember = "cls-hv1";

    /// <summary><c>owl:hasValue</c>: things with the value are members of the class.</summary>
    public const string HasValueClass = "cls-hv2";

    /// <summary>All rules, in the order they run within a round.</summary>
    public static readonly IReadOnlyList<string> All =
    [
        SubPropertyOfTransitive, SubClassOfTransitive, SubPropertyOf, SubClassOf, Domain, Range,
        InverseOf, InverseOfBackward, Transitive, Symmetric, HasValueMember, HasValueClass,
    ];
}
