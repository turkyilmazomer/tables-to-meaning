using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Tests.Fixtures;

/// <summary>
/// A schema that triggers every metric rule: order lines with price, quantity and discount; legs with a delay in
/// minutes, passengers and a path to seat capacity; flights with two references to stations (an ambiguous path).
/// </summary>
internal static class SalesSchema
{
    public static readonly SchemaModel Schema = new(
        [
            Table("Customer", Pk("CustomerId"), Text("Name")),
            Table("Orders", Pk("OrderId"), Int("CustomerId"), new ColumnInfo("Freight", "NUMERIC", true, 0, false)),
            Table(
                "OrderLine",
                Pk("LineId"),
                Int("OrderId"),
                Int("ProductId"),
                new ColumnInfo("UnitPrice", "NUMERIC(10,2)", false, 0, false),
                Int("Quantity"),
                new ColumnInfo("Discount", "REAL", false, 0, false)),
            Table("Product", Pk("ProductId"), Text("Name"), new ColumnInfo("Price", "NUMERIC", true, 0, false)),
            Table("Station", new ColumnInfo("STN_CD", "TEXT", false, 1, true), Text("STN_NM")),
            Table("Flight", new ColumnInfo("FLT_NO", "TEXT", false, 1, true), new ColumnInfo("DEP_STN", "TEXT", false, 0, false), new ColumnInfo("ARR_STN", "TEXT", false, 0, false)),
            Table("AircraftType", new ColumnInfo("TYP_CD", "TEXT", false, 1, true), Int("SEAT_CAP")),
            Table("Aircraft", new ColumnInfo("REG", "TEXT", false, 1, true), new ColumnInfo("TYP_CD", "TEXT", false, 0, false)),
            Table("Leg", Pk("LEG_ID"), new ColumnInfo("FLT_NO", "TEXT", false, 0, false), new ColumnInfo("REG", "TEXT", false, 0, false), Int("DLY_MIN"), Int("PAX_CNT")),
        ],
        [
            Fk("Orders", "CustomerId", "Customer", "CustomerId"),
            Fk("OrderLine", "OrderId", "Orders", "OrderId"),
            Fk("OrderLine", "ProductId", "Product", "ProductId"),
            Fk("Flight", "DEP_STN", "Station", "STN_CD"),
            Fk("Flight", "ARR_STN", "Station", "STN_CD"),
            Fk("Aircraft", "TYP_CD", "AircraftType", "TYP_CD"),
            Fk("Leg", "REG", "Aircraft", "REG"),
            Fk("Leg", "FLT_NO", "Flight", "FLT_NO"),
        ]);

    private static TableInfo Table(string name, params ColumnInfo[] columns) => new(name, columns, 10);

    private static ColumnInfo Pk(string name) => new(name, "INTEGER", false, 1, true);

    private static ColumnInfo Text(string name) => new(name, "NVARCHAR(120)", true, 0, false);

    private static ColumnInfo Int(string name) => new(name, "INTEGER", true, 0, false);

    private static ForeignKeyInfo Fk(string fromTable, string fromColumn, string toTable, string toColumn) =>
        new(ForeignKeyInfo.CreateId(fromTable, [fromColumn], toTable, [toColumn]), fromTable, [fromColumn], toTable, [toColumn],
            Provenance.Direct(new Evidence("declared-foreign-key", "declared")));
}
