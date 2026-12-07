using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Tests;

public sealed class DirectMapperTests
{
    private const string BaseIri = "https://example.org/test/";

    private static readonly SchemaModel Schema = new(
        [
            new TableInfo("Employee", [Column("EmployeeId", "INTEGER", 1), Column("ReportsTo", "INTEGER"), Column("Name", "TEXT")], 8),
            new TableInfo("Order Details", [Column("OrderId", "INTEGER", 1), Column("UnitPrice", "NUMERIC")], 10),
            new TableInfo("Orders", [Column("OrderId", "INTEGER", 1), Column("EmployeeId", "INTEGER")], 5),
        ],
        [
            ForeignKey("Employee", "ReportsTo", "Employee", "EmployeeId", Provenance.Direct(new Evidence("declared-foreign-key", "declared"))),
            ForeignKey("Order Details", "OrderId", "Orders", "OrderId", new Provenance(ProvenanceKind.Inferred, 0.97, [new Evidence("value-coverage", "97%", 0.97)], "inferred")),
        ]);

    [Fact]
    public void Maps_every_table_to_a_class_and_every_column_to_a_data_property()
    {
        var ontology = DirectMapper.Map(Schema, BaseIri);

        ontology.BaseIri.ShouldBe(BaseIri);
        ontology.Classes.Select(ontClass => ontClass.Id).ShouldBe(["Employee", "OrderDetails", "Orders"]);
        ontology.Classes.Single(ontClass => ontClass.Id == "OrderDetails").SourceTable.ShouldBe("Order Details");
        ontology.DataProperties.Count.ShouldBe(7);
        var unitPrice = ontology.DataProperties.Single(property => property.Id == "OrderDetails.UnitPrice");
        unitPrice.DomainClassId.ShouldBe("OrderDetails");
        unitPrice.Range.ShouldBe(XsdDatatype.XsdDecimal);
        ontology.Metrics.ShouldBeEmpty();
        ontology.Classes.ShouldAllBe(ontClass => ontClass.Provenance.Kind == ProvenanceKind.DirectMapping);
    }

    [Fact]
    public void Maps_foreign_keys_to_object_properties_and_keeps_their_provenance()
    {
        var ontology = DirectMapper.Map(Schema, BaseIri);

        var reportsTo = ontology.ObjectProperties.Single(property => property.Id == "Employee.ref-ReportsTo");
        reportsTo.DomainClassId.ShouldBe("Employee");
        reportsTo.RangeClassId.ShouldBe("Employee");
        reportsTo.Characteristics.ShouldBeEmpty();

        var inferred = ontology.ObjectProperties.Single(property => property.Id == "OrderDetails.ref-OrderId");
        inferred.RangeClassId.ShouldBe("Orders");
        inferred.Provenance.Kind.ShouldBe(ProvenanceKind.Inferred);
        inferred.Provenance.Confidence.ShouldBe(0.97);
        inferred.SourceForeignKeyId.ShouldBe("Order Details.OrderId->Orders.OrderId");
    }

    [Fact]
    public void Output_is_deterministic_regardless_of_input_order()
    {
        var shuffled = Schema with { Tables = [.. Schema.Tables.Reverse()], ForeignKeys = [.. Schema.ForeignKeys.Reverse()] };

        var first = DirectMapper.Map(Schema, BaseIri);
        var second = DirectMapper.Map(shuffled, BaseIri);

        second.Classes.Select(ontClass => ontClass.Id).ShouldBe(first.Classes.Select(ontClass => ontClass.Id));
        second.DataProperties.Select(property => property.Id).ShouldBe(first.DataProperties.Select(property => property.Id));
        second.ObjectProperties.Select(property => property.Id).ShouldBe(first.ObjectProperties.Select(property => property.Id));
    }

    [Fact]
    public void Rejects_a_base_iri_without_a_trailing_separator() =>
        Should.Throw<ArgumentException>(() => DirectMapper.Map(Schema, "https://example.org/test"));

    private static ColumnInfo Column(string name, string type, int primaryKeyOrdinal = 0) =>
        new(name, type, primaryKeyOrdinal == 0, primaryKeyOrdinal, primaryKeyOrdinal == 1);

    private static ForeignKeyInfo ForeignKey(string fromTable, string fromColumn, string toTable, string toColumn, Provenance provenance) =>
        new(ForeignKeyInfo.CreateId(fromTable, [fromColumn], toTable, [toColumn]), fromTable, [fromColumn], toTable, [toColumn], provenance);
}
