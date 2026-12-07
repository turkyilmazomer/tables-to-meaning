using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Domain.Guided;

/// <summary>Direction of a relationship relative to its source (foreign key or link table key order).</summary>
public enum RelationshipDirection
{
    /// <summary>From the referencing table to the referenced table (for link tables: first key target to second).</summary>
    Forward,

    /// <summary>The opposite direction.</summary>
    Reverse,
}

/// <summary>A step 2 answer.</summary>
/// <param name="Label">Business label.</param>
/// <param name="Description">Optional one-sentence description.</param>
/// <param name="Synonyms">Other words for the concept.</param>
/// <param name="ColumnLabels">Optional readable labels for columns ("Use as attribute labels"); not scored.</param>
public sealed record NameValue(
    string Label,
    string? Description,
    IReadOnlyList<string> Synonyms,
    IReadOnlyDictionary<string, string>? ColumnLabels = null);

/// <summary>A step 3 answer.</summary>
/// <param name="Name">Relationship name (becomes the property's local name).</param>
/// <param name="Direction">Direction.</param>
/// <param name="Characteristics">OWL characteristics.</param>
/// <param name="InferChain">Also create a transitive chain property that this one is a sub-property of.</param>
/// <param name="Inverse">Optional name of the inverse relationship.</param>
/// <param name="DefineValueClasses">
/// For a relationship to a small enumeration: also define one class per value (<c>owl:hasValue</c>), for example
/// "Aircraft (Active)"; not scored.
/// </param>
public sealed record RelationshipValue(
    string Name,
    RelationshipDirection Direction,
    IReadOnlyList<PropertyCharacteristic> Characteristics,
    bool InferChain,
    string? Inverse,
    bool DefineValueClasses = false);

/// <summary>How a metric value is displayed.</summary>
public enum MetricFormat
{
    /// <summary>A plain number.</summary>
    Number,

    /// <summary>A money amount.</summary>
    Currency,

    /// <summary>A percentage (the expression returns 0–100).</summary>
    Percent,

    /// <summary>A duration in minutes.</summary>
    Minutes,
}

/// <summary>A step 4 answer: a certified metric definition.</summary>
/// <param name="Label">Business label.</param>
/// <param name="Description">Optional one-sentence description.</param>
/// <param name="Grain">The table one row of which is counted once; joins start here.</param>
/// <param name="Expression">Aggregate SQL expression with <c>Table.Column</c> references.</param>
/// <param name="Format">Display format.</param>
/// <param name="Result">The value on this database, computed by the server through the SQL guard (never taken from the client).</param>
public sealed record MetricValue(
    string Label,
    string? Description,
    string Grain,
    string Expression,
    MetricFormat Format,
    double? Result = null);

/// <summary>An answer to one guided item; exactly one member is set, matching the step.</summary>
/// <param name="Role">Step 1 answer.</param>
/// <param name="Name">Step 2 answer.</param>
/// <param name="Relationship">Step 3 answer.</param>
/// <param name="Metric">Step 4 answer.</param>
public sealed record DecisionValue(TableRole? Role = null, NameValue? Name = null, RelationshipValue? Relationship = null, MetricValue? Metric = null)
{
    /// <summary>Gets a value indicating whether the value has the shape a step expects.</summary>
    /// <param name="step">The step.</param>
    /// <returns><see langword="true"/> when exactly the step's member is set.</returns>
    public bool FitsStep(GuidedStepKind step)
    {
        object?[] members = [Role, Name, Relationship, Metric];
        var stepMember = step switch
        {
            GuidedStepKind.ClassifyTables => Role,
            GuidedStepKind.NameConcepts => (object?)Name,
            GuidedStepKind.DefineRelationships => Relationship,
            GuidedStepKind.DefineMetrics => Metric,
            _ => null,
        };
        return stepMember is not null && members.Count(member => member is not null) == 1;
    }
}
