using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Tests.Fixtures;

/// <summary>
/// A small schema covering every rule: a pure link table (PlaylistTrack), an association with attributes (OrderLine),
/// an enumeration (Genre), a short list referenced only by a link table (Playlist), a large lookup (Artist)
/// and a self-referencing key (Employee.ReportsTo).
/// </summary>
internal static class MusicSchema
{
    public static readonly SchemaModel Schema = new(
        [
            Table("Album", 30, Pk("AlbumId"), Text("Title"), Int("ArtistId")),
            Table("Artist", 120, Pk("ArtistId"), Text("Name")),
            Table("Employee", 8, Pk("EmployeeId"), Text("Name"), Int("ReportsTo")),
            Table("Genre", 5, Pk("GenreId"), Text("Name")),
            Table("Orders", 40, Pk("OrderId"), new ColumnInfo("PlacedAt", "DATETIME", true, 0, false)),
            Table("OrderLine", 90, Pk("OrderId", 1), Pk("TrackId", 2), Int("Quantity")),
            Table("Playlist", 3, Pk("PlaylistId"), Text("Name")),
            Table("PlaylistTrack", 60, Pk("PlaylistId", 1), Pk("TrackId", 2)),
            Table("Track", 200, Pk("TrackId"), Text("Name"), Int("AlbumId"), Int("GenreId")),
        ],
        [
            Fk("Album", "ArtistId", "Artist", "ArtistId"),
            Fk("Employee", "ReportsTo", "Employee", "EmployeeId"),
            Fk("OrderLine", "OrderId", "Orders", "OrderId"),
            Fk("OrderLine", "TrackId", "Track", "TrackId"),
            Fk("PlaylistTrack", "PlaylistId", "Playlist", "PlaylistId"),
            Fk("PlaylistTrack", "TrackId", "Track", "TrackId"),
            Fk("Track", "AlbumId", "Album", "AlbumId"),
            Fk("Track", "GenreId", "Genre", "GenreId"),
        ]);

    public static TableInfo TableNamed(string name) => Schema.FindTable(name)!;

    public static ForeignKeyInfo ForeignKeyFrom(string table, string column) =>
        Schema.ForeignKeys.Single(foreignKey => foreignKey.FromTable == table && foreignKey.FromColumns.SequenceEqual([column]));

    private static TableInfo Table(string name, long rows, params ColumnInfo[] columns) => new(name, columns, rows);

    private static ColumnInfo Pk(string name, int ordinal = 1) => new(name, "INTEGER", false, ordinal, ordinal == 1);

    private static ColumnInfo Text(string name) => new(name, "NVARCHAR(120)", true, 0, false);

    private static ColumnInfo Int(string name) => new(name, "INTEGER", true, 0, false);

    private static ForeignKeyInfo Fk(string fromTable, string fromColumn, string toTable, string toColumn) =>
        new(ForeignKeyInfo.CreateId(fromTable, [fromColumn], toTable, [toColumn]), fromTable, [fromColumn], toTable, [toColumn],
            Provenance.Direct(new Evidence("declared-foreign-key", "declared")));
}
