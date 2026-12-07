using System.Text.Json;
using TablesToMeaning.Domain.Guided.Rules;
using TablesToMeaning.Domain.Tests.Fixtures;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Domain.Tests;

/// <summary>Reason codes: the server's English texts and the UI's resources have the same codes and placeholders.</summary>
public sealed class ReasonTextsTests
{
    private const string Prefix = "reason.";

    [Fact]
    public void Every_reason_code_is_in_the_ui_resources_with_the_same_placeholders()
    {
        using var resources = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryPaths.Root, "web", "src", "i18n", "en.json")));
        var ui = resources.RootElement.EnumerateObject()
            .Where(property => property.Name.StartsWith(Prefix, StringComparison.Ordinal))
            .ToDictionary(property => property.Name[Prefix.Length..], property => property.Value.GetString()!, StringComparer.Ordinal);

        ui.Keys.ShouldBe(ReasonTexts.Templates.Keys, ignoreOrder: true);
        foreach (var (code, template) in ReasonTexts.Templates)
        {
            ReasonTexts.Placeholders(ui[code]).ShouldBe(ReasonTexts.Placeholders(template), ignoreOrder: true, code);
        }
    }

    [Fact]
    public void Rules_give_codes_whose_english_text_reads_as_before()
    {
        var link = ClassificationRules.Suggest(MusicSchema.Schema, MusicSchema.TableNamed("PlaylistTrack"));
        var chain = RelationshipRules.SuggestForForeignKey(MusicSchema.ForeignKeyFrom("Employee", "ReportsTo"), Answers.With());

        link.Reasons.Single().Code.ShouldBe("classify.linkTable");
        link.Reason.ShouldBe("The primary key is two foreign keys (PlaylistId, TrackId) and there are no other columns.");
        chain.Reasons.Select(reason => reason.Code).ShouldBe(["relationship.nameKept", "relationship.chain"]);
        chain.Reason.ShouldBe("'ReportsTo' does not end in an id suffix, so its name is kept. It references its own table, so it is proposed as transitive (a chain).");
        ReasonTexts.Text("nope", new Dictionary<string, string>()).ShouldBe("nope");
        ReasonTexts.Text("name.split", new Dictionary<string, string>()).ShouldBe("Split '{table}' into words and singularized the last word.");
        Evidence.Coded("C1", link.Reasons[0]).Description.ShouldBe(link.Reason);
    }
}
