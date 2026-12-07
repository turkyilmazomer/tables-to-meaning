namespace TablesToMeaning.Domain.Ontology;

/// <summary>A value of a small enumeration (a row of its table).</summary>
/// <param name="Key">The key value.</param>
/// <param name="Label">The readable label (the first text column).</param>
public sealed record EnumerationMember(string Key, string Label);

/// <summary>
/// A class defined by one enumeration value (<c>owl:hasValue</c>): for example "Aircraft (Active)" is everything whose
/// status is Active. A subclass of <see cref="BaseClassId"/>; the reasoner sorts individuals into it.
/// </summary>
/// <param name="Id">Local name.</param>
/// <param name="Label">Label, for example <c>Aircraft (Active)</c>.</param>
/// <param name="BaseClassId">The class it specializes.</param>
/// <param name="PropertyId">The relationship to the enumeration.</param>
/// <param name="ValueIri">The enumeration individual.</param>
/// <param name="Provenance">The step 3 decision that asked for it.</param>
public sealed record OntValueClass(string Id, string Label, string BaseClassId, string PropertyId, string ValueIri, Provenance Provenance);
