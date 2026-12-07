using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Metrics;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Mapping;

/// <summary>
/// Builds the R2RML mapping from the ontology. Every concept or enumeration table gets a triples map: subjects from the
/// primary key (or <c>rowid</c>), the class (or <c>skos:Concept</c> with <c>skos:inScheme</c> and <c>skos:prefLabel</c>
/// for enumerations), one literal per column except BLOBs, and one IRI per forward relationship. Relationships point
/// at IRIs built from the foreign key values (a template, not a join), so a dangling reference stays visible. Reverse
/// relationships and link tables get their own triples maps. Text dates are normalized in an R2RML view.
/// Inverse and chain properties are not mapped: the reasoner infers them.
/// </summary>
public static class MappingBuilder
{
    private const string RowId = "rowid";

    /// <summary>Builds the mapping.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="state">The guided state (roles, relationship directions).</param>
    /// <param name="ontology">The ontology built from the same state.</param>
    /// <returns>The mapping.</returns>
    public static MappingModel Build(SchemaModel schema, GuidedSessionState state, OntologyModel ontology)
    {
        var context = new Context(schema, state, ontology, DataIris.DataNamespace(ontology.BaseIri));
        var maps = new List<TriplesMap>();
        foreach (var ontClass in ontology.Classes.OrderBy(ontClass => ontClass.Id, StringComparer.Ordinal))
        {
            if (schema.FindTable(ontClass.SourceTable) is { } table)
            {
                maps.Add(ClassMap(context, ontClass, table, maps));
            }
        }

        return new MappingModel(ontology.BaseIri, context.DataNamespace, [.. maps.OrderBy(map => map.Id, StringComparer.Ordinal)]);
    }

    /// <summary>The class map of a table; reverse relationships found on the way are added to <paramref name="maps"/>.</summary>
    private static TriplesMap ClassMap(Context context, OntClass ontClass, TableInfo table, List<TriplesMap> maps)
    {
        var keys = KeyColumns(table);
        var properties = context.Ontology.DataProperties
            .Where(property => property.DomainClassId == ontClass.Id && property.Range != XsdDatatype.XsdBase64Binary)
            .ToList();
        var objects = new List<PredicateObjectMap>();
        var isEnumeration = ontClass.Role == TableRole.Enumeration;
        if (isEnumeration)
        {
            objects.Add(new PredicateObjectMap(RdfVocabulary.SkosInScheme, ObjectMapKind.Constant, Constant: context.Iri(ontClass.Id)));
            if (LabelColumn(table) is { } label)
            {
                objects.Add(new PredicateObjectMap(RdfVocabulary.SkosPrefLabel, ObjectMapKind.Column, label.Name, XsdDatatype.XsdString));
            }
        }

        objects.AddRange(properties.Select(property => new PredicateObjectMap(context.Iri(property.Id), ObjectMapKind.Column, property.SourceColumn, property.Range)));
        foreach (var (property, foreignKey, forward) in context.ForeignKeyRelationships(table.Name))
        {
            var target = context.TargetTemplate(foreignKey, forward ? foreignKey.ToTable : foreignKey.FromTable);
            if (target is null)
            {
                continue;
            }

            if (forward)
            {
                objects.Add(new PredicateObjectMap(context.Iri(property.Id), ObjectMapKind.Template, Template: target));
            }
            else
            {
                maps.Add(ReverseMap(context, property, foreignKey, table, keys));
            }
        }

        maps.AddRange(context.LinkMaps(table.Name));
        var (sql, isView) = Select(table, properties, keys);
        return new TriplesMap(
            ontClass.Id,
            table.Name,
            sql,
            isView,
            new IriTemplate(ontClass.Id, keys),
            isEnumeration ? RdfVocabulary.SkosConcept : context.Iri(ontClass.Id),
            objects);
    }

    private static TriplesMap ReverseMap(Context context, OntObjectProperty property, ForeignKeyInfo foreignKey, TableInfo table, IReadOnlyList<string> keys)
    {
        var subject = context.TargetTemplate(foreignKey, foreignKey.ToTable)!;
        var columns = keys.Concat(foreignKey.FromColumns).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return new TriplesMap(
            $"{property.Id}.reverse",
            table.Name,
            SelectColumns(table, columns),
            keys.Contains(RowId),
            subject,
            null,
            [new PredicateObjectMap(context.Iri(property.Id), ObjectMapKind.Template, Template: new IriTemplate(context.ClassId(table.Name), keys))]);
    }

    private static List<string> KeyColumns(TableInfo table)
    {
        var primaryKey = table.GetPrimaryKey().Select(column => column.Name).ToList();
        return primaryKey.Count > 0 ? primaryKey : [RowId];
    }

    private static ColumnInfo? LabelColumn(TableInfo table) =>
        table.Columns.FirstOrDefault(column => !column.IsPrimaryKey && SqlTypeMapper.ToXsd(column.DeclaredType) == XsdDatatype.XsdString);

    /// <summary>The logical table: a plain table read, or an R2RML view when dates are normalized or rows have no key.</summary>
    private static (string Sql, bool IsView) Select(TableInfo table, List<OntDataProperty> properties, List<string> keys)
    {
        var isView = keys.Contains(RowId) || properties.Any(property => property.Range is XsdDatatype.XsdDate or XsdDatatype.XsdDateTime);
        var items = properties.Select(property => Item(property.SourceColumn, property.Range)).ToList();
        foreach (var key in keys.Where(key => properties.All(property => !string.Equals(property.SourceColumn, key, StringComparison.OrdinalIgnoreCase))))
        {
            items.Insert(0, key == RowId ? $"rowid AS {SqlIdentifier.Quote(RowId)}" : SqlIdentifier.Quote(key));
        }

        return ($"SELECT {string.Join(", ", items)} FROM {SqlIdentifier.Quote(table.Name)}", isView);
    }

    private static string SelectColumns(TableInfo table, IEnumerable<string> columns) =>
        $"SELECT {string.Join(", ", columns.Select(column => column == RowId ? $"rowid AS {SqlIdentifier.Quote(RowId)}" : SqlIdentifier.Quote(column)))} FROM {SqlIdentifier.Quote(table.Name)}";

    /// <summary>Selects a column; dates become XSD lexical forms, and values that are not dates are kept so SHACL can report them.</summary>
    private static string Item(string column, XsdDatatype range)
    {
        var quoted = SqlIdentifier.Quote(column);
        return range switch
        {
            XsdDatatype.XsdDateTime => $"COALESCE(strftime('%Y-%m-%dT%H:%M:%S', {quoted}), {quoted}) AS {quoted}",
            XsdDatatype.XsdDate => $"COALESCE(date({quoted}), {quoted}) AS {quoted}",
            _ => quoted,
        };
    }

    /// <summary>Shared lookups.</summary>
    private sealed class Context(SchemaModel schema, GuidedSessionState state, OntologyModel ontology, string dataNamespace)
    {
        private readonly Dictionary<string, string> _classIds = ontology.Classes.ToDictionary(ontClass => ontClass.SourceTable, ontClass => ontClass.Id, StringComparer.OrdinalIgnoreCase);

        public OntologyModel Ontology => ontology;

        public string DataNamespace => dataNamespace;

        public string Iri(string localName) => ontology.BaseIri + localName;

        public string ClassId(string table) => _classIds[table];

        /// <summary>Relationships mapped from foreign keys of a table, with whether they point away from it.</summary>
        public IEnumerable<(OntObjectProperty Property, ForeignKeyInfo ForeignKey, bool Forward)> ForeignKeyRelationships(string table)
        {
            foreach (var property in ontology.ObjectProperties.Where(property => property.Source == ObjectPropertySource.ForeignKey))
            {
                var foreignKey = schema.ForeignKeys.FirstOrDefault(candidate => candidate.Id == property.SourceForeignKeyId);
                if (foreignKey is null || !string.Equals(foreignKey.FromTable, table, StringComparison.OrdinalIgnoreCase)
                    || !_classIds.ContainsKey(foreignKey.ToTable))
                {
                    continue;
                }

                yield return (property, foreignKey, IsForward(GuidedItemCatalog.ForeignKeyTarget(foreignKey), property, _classIds[foreignKey.FromTable]));
            }
        }

        public IEnumerable<TriplesMap> LinkMaps(string table)
        {
            foreach (var property in ontology.ObjectProperties.Where(property => property.Source == ObjectPropertySource.LinkTable))
            {
                var linkTable = schema.FindTable(property.SourceForeignKeyId);
                var keys = linkTable is null ? [] : GuidedItemCatalog.LinkKeys(schema, linkTable);
                if (linkTable is null || keys.Count != 2 || !string.Equals(keys[0].ToTable, table, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var forward = IsForward(linkTable.Name, property, _classIds[keys[0].ToTable]);
                var (from, to) = forward ? (keys[0], keys[1]) : (keys[1], keys[0]);
                var subject = TargetTemplate(from, from.ToTable);
                var target = TargetTemplate(to, to.ToTable);
                if (subject is null || target is null)
                {
                    continue;
                }

                yield return new TriplesMap(
                    linkTable.Name.Replace(' ', '_'),
                    linkTable.Name,
                    SelectColumns(linkTable, keys.SelectMany(key => key.FromColumns).Distinct(StringComparer.OrdinalIgnoreCase)),
                    false,
                    subject,
                    null,
                    [new PredicateObjectMap(Iri(property.Id), ObjectMapKind.Template, Template: target)]);
            }
        }

        /// <summary>
        /// The IRI template of the table a foreign key references, filled from the foreign key's own columns (ordered like
        /// the referenced primary key); null when the foreign key does not reference the primary key.
        /// </summary>
        public IriTemplate? TargetTemplate(ForeignKeyInfo foreignKey, string referencedTable)
        {
            var target = schema.FindTable(foreignKey.ToTable);
            var primaryKey = target?.GetPrimaryKey().Select(column => column.Name).ToList() ?? [];
            if (primaryKey.Count != foreignKey.ToColumns.Count
                || !primaryKey.All(key => foreignKey.ToColumns.Contains(key, StringComparer.OrdinalIgnoreCase)))
            {
                return null;
            }

            if (!string.Equals(referencedTable, foreignKey.ToTable, StringComparison.OrdinalIgnoreCase))
            {
                return new IriTemplate(ClassId(referencedTable), KeyColumns(schema.FindTable(referencedTable)!));
            }

            var columns = primaryKey
                .Select(key => foreignKey.FromColumns[foreignKey.ToColumns.ToList().FindIndex(column => string.Equals(column, key, StringComparison.OrdinalIgnoreCase))])
                .ToList();
            return new IriTemplate(ClassId(foreignKey.ToTable), columns);
        }

        private bool IsForward(string targetId, OntObjectProperty property, string sourceClass)
        {
            var direction = state.Find(GuidedStepKind.DefineRelationships, targetId)?.Value.Relationship?.Direction ?? RelationshipDirection.Forward;
            return property.DomainClassId == sourceClass && (property.DomainClassId != property.RangeClassId || direction == RelationshipDirection.Forward);
        }
    }
}
