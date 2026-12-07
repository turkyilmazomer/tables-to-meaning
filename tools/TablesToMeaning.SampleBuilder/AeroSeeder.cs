using Microsoft.Data.Sqlite;

namespace TablesToMeaning.SampleBuilder;

/// <summary>Builds samples/aero/db.sqlite: 10 tables, primary keys only, no foreign key constraints.</summary>
internal static class AeroSeeder
{
    /// <summary>Tables in creation order with their DDL. Column order matches the generator's rows.</summary>
    private static readonly (string Table, string Ddl)[] Tables =
    [
        ("ARL", "CREATE TABLE ARL (ARL_CD TEXT PRIMARY KEY, ARL_ICAO TEXT NOT NULL, ARL_NM TEXT NOT NULL, CTRY_CD TEXT NOT NULL)"),
        ("STN", "CREATE TABLE STN (STN_CD TEXT PRIMARY KEY, ICAO_CD TEXT NOT NULL, STN_NM TEXT NOT NULL, CTY_NM TEXT NOT NULL, CTRY_CD TEXT NOT NULL, TZ_OFS INTEGER NOT NULL)"),
        ("ACT_TYP", "CREATE TABLE ACT_TYP (TYP_CD TEXT PRIMARY KEY, MFR_NM TEXT NOT NULL, SEAT_CAP INTEGER NOT NULL, MTOW_KG INTEGER NOT NULL)"),
        ("ACT_STS", "CREATE TABLE ACT_STS (STS_CD TEXT PRIMARY KEY, STS_DSC TEXT NOT NULL)"),
        ("RNK", "CREATE TABLE RNK (RNK_CD TEXT PRIMARY KEY, RNK_DSC TEXT NOT NULL)"),
        ("ACT", "CREATE TABLE ACT (ACT_REG TEXT PRIMARY KEY, TYP_CD TEXT NOT NULL, ARL_CD TEXT NOT NULL, STS_CD TEXT NOT NULL, DLV_DT TEXT NOT NULL)"),
        ("FLT", "CREATE TABLE FLT (FLT_NO TEXT PRIMARY KEY, ARL_CD TEXT NOT NULL, DEP_STN TEXT NOT NULL, ARR_STN TEXT NOT NULL, STD_LCL TEXT NOT NULL, BLK_MIN INTEGER NOT NULL)"),
        ("CRW_MBR", "CREATE TABLE CRW_MBR (EMP_NO INTEGER PRIMARY KEY, CRW_NM TEXT NOT NULL, RNK_CD TEXT NOT NULL, ARL_CD TEXT NOT NULL, BASE_STN TEXT NOT NULL, SUPV_EMP INTEGER)"),
        ("FLT_LEG", "CREATE TABLE FLT_LEG (LEG_ID INTEGER PRIMARY KEY, FLT_NO TEXT NOT NULL, LEG_DT TEXT NOT NULL, ACT_REG TEXT NOT NULL, ATD_UTC TEXT NOT NULL, ATA_UTC TEXT NOT NULL, DLY_MIN INTEGER NOT NULL, DLY_CD TEXT, PAX_CNT INTEGER NOT NULL)"),
        ("CRW_ASG", "CREATE TABLE CRW_ASG (LEG_ID INTEGER NOT NULL, EMP_NO INTEGER NOT NULL, PRIMARY KEY (LEG_ID, EMP_NO))"),
    ];

    public static async Task<int> RunAsync(string repositoryRoot, bool updateChecksum, CancellationToken cancellationToken)
    {
        var sampleDirectory = Path.Combine(repositoryRoot, "samples", "aero");
        var referencePath = Path.Combine(sampleDirectory, "source", "reference-data.json");
        var databasePath = Path.Combine(sampleDirectory, "db.sqlite");

        var generator = new AeroGenerator(AeroReference.Load(referencePath));
        generator.Generate();

        var temporaryPath = databasePath + ".building";
        File.Delete(temporaryPath);
        await WriteAsync(temporaryPath, generator.Rows, cancellationToken);
        File.Move(temporaryPath, databasePath, overwrite: true);

        foreach (var (table, _) in Tables)
        {
            Console.WriteLine($"content   {table} {generator.Rows[table].Count} rows");
        }

        await Checksums.VerifyOrUpdateAsync(databasePath, updateChecksum, cancellationToken);
        return ExitCodes.Success;
    }

    private static async Task WriteAsync(string path, Dictionary<string, List<object?[]>> rows, CancellationToken cancellationToken)
    {
        var connectionString = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString();
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using (var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken))
        {
            foreach (var (table, ddl) in Tables)
            {
                await using (var create = connection.CreateCommand())
                {
                    create.Transaction = transaction;
#pragma warning disable S2077 // Constant DDL from this file.
                    create.CommandText = ddl;
#pragma warning restore S2077
                    await create.ExecuteNonQueryAsync(cancellationToken);
                }

                await InsertAsync(connection, transaction, table, rows[table], cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        await using var vacuum = connection.CreateCommand();
        vacuum.CommandText = "VACUUM;";
        await vacuum.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task InsertAsync(SqliteConnection connection, SqliteTransaction transaction, string table, List<object?[]> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return;
        }

        var width = rows[0].Length;
        await using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        var placeholders = string.Join(", ", Enumerable.Range(0, width).Select(index => $"$p{index}"));
#pragma warning disable S2077 // Table names come from the constant list above; values are bound parameters.
        insert.CommandText = $"INSERT INTO {table} VALUES ({placeholders});";
#pragma warning restore S2077
        var parameters = Enumerable.Range(0, width).Select(index => insert.Parameters.Add($"$p{index}", SqliteType.Text)).ToArray();
        foreach (var row in rows)
        {
            for (var index = 0; index < width; index++)
            {
                parameters[index].SqliteType = row[index] is int ? SqliteType.Integer : SqliteType.Text;
                parameters[index].Value = row[index] ?? DBNull.Value;
            }

            await insert.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
