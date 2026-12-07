using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TablesToMeaning.Infrastructure.Samples;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Infrastructure.Tests;

public sealed class FileSampleCatalogTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("op-samples-");

    [Fact]
    public void Lists_the_bundled_samples_with_their_databases()
    {
        var catalog = Create(RepositoryPaths.Samples);

        catalog.List().Select(sample => sample.Id).ShouldBe(["aero", "chinook", "northwind"]);
        catalog.Find("chinook").ShouldNotBeNull().License.ShouldBe("MIT");
        catalog.Find("chinook").ShouldNotBeNull().Synthetic.ShouldBeFalse();
        catalog.Find("aero").ShouldNotBeNull().Synthetic.ShouldBeTrue();
        File.Exists(catalog.Find("northwind").ShouldNotBeNull().DatabasePath).ShouldBeTrue();
        catalog.Find("Chinook").ShouldBeNull();
    }

    [Fact]
    public void Skips_samples_whose_id_or_database_is_invalid()
    {
        WriteSample("mismatch", """{"id":"other","title":"T","description":"D","database":"db.sqlite","license":"MIT","attribution":"A"}""", withDatabase: true);
        WriteSample("missing-db", """{"id":"missing-db","title":"T","description":"D","database":"db.sqlite","license":"MIT","attribution":"A"}""", withDatabase: false);
        WriteSample("escape", """{"id":"escape","title":"T","description":"D","database":"../mismatch/db.sqlite","license":"MIT","attribution":"A"}""", withDatabase: false);
        WriteSample("valid", """{"id":"valid","title":"T","description":"D","database":"db.sqlite","license":"MIT","attribution":"A"}""", withDatabase: true);

        Create(_temp.FullName).List().Select(sample => sample.Id).ShouldBe(["valid"]);
    }

    public void Dispose() => _temp.Delete(recursive: true);

    private static FileSampleCatalog Create(string root) =>
        new(Options.Create(new SampleOptions { Path = root }), NullLogger<FileSampleCatalog>.Instance);

    private void WriteSample(string folder, string manifest, bool withDatabase)
    {
        var directory = Directory.CreateDirectory(Path.Combine(_temp.FullName, folder));
        File.WriteAllText(Path.Combine(directory.FullName, "sample.json"), manifest);
        if (withDatabase)
        {
            File.WriteAllBytes(Path.Combine(directory.FullName, "db.sqlite"), [0]);
        }
    }
}
