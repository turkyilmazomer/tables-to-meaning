using System.Text.Json;
using TablesToMeaning.Application.Errors;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Application.Tests;

/// <summary>User-facing error codes: the server's English texts and the UI's resources have the same codes and placeholders.</summary>
public sealed class UserErrorsTests
{
    private const string Prefix = "error.";

    [Fact]
    public void Every_error_code_is_in_the_ui_resources_with_the_same_placeholders()
    {
        using var resources = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryPaths.Root, "web", "src", "i18n", "en.json")));
        var ui = resources.RootElement.EnumerateObject()
            .Where(property => property.Name.StartsWith(Prefix, StringComparison.Ordinal))
            .ToDictionary(property => property.Name[Prefix.Length..], property => property.Value.GetString()!, StringComparer.Ordinal);

        ui.Keys.ShouldBe(UserErrors.Templates.Keys, ignoreOrder: true);
        foreach (var (code, template) in UserErrors.Templates)
        {
            UserErrors.Placeholders(ui[code]).ShouldBe(UserErrors.Placeholders(template), ignoreOrder: true, code);
        }
    }

    [Fact]
    public void An_error_reads_as_its_template_with_the_parameters()
    {
        UserError.Of("upload.tooManyTables", ("tables", "120"), ("limit", "100")).Text.ShouldBe("The database has 120 tables; the limit is 100.");
        UserError.Of("guard.timeout", ("seconds", "2")).Text.ShouldBe("The query ran longer than 2 seconds.");
        UserErrors.Text("nope", new Dictionary<string, string>()).ShouldBe("nope");
    }
}
