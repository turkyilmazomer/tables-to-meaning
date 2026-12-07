using TablesToMeaning.Application.Ingest;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Infrastructure.Tests.Fixtures;

/// <summary>The bundled sample databases, opened read-only from the repository.</summary>
public static class SampleDatabases
{
    public const string Northwind = "northwind";
    public const string Chinook = "chinook";
    public const string Aero = "aero";

    public static TheoryData<string> All => new() { Aero, Chinook, Northwind };

    /// <summary>Samples whose schema declares every foreign key.</summary>
    public static TheoryData<string> WithDeclaredForeignKeys => new() { Chinook, Northwind };

    public static IngestedDatabase Ingested(string sampleId)
    {
        var path = RepositoryPaths.SampleDatabase(sampleId);
        return new IngestedDatabase(path, new FileInfo(path).Length, 0);
    }
}
