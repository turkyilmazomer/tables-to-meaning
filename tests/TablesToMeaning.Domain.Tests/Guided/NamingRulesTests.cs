using TablesToMeaning.Domain.Guided.Rules;

namespace TablesToMeaning.Domain.Tests.Guided;

public sealed class NamingRulesTests
{
    [Theory]
    [InlineData("InvoiceLine", "Invoice Line")]
    [InlineData("MediaType", "Media Type")]
    [InlineData("Order Details", "Order Detail")]
    [InlineData("Categories", "Category")]
    [InlineData("CustomerDemographics", "Customer Demographic")]
    [InlineData("order_lines", "Order Line")]
    [InlineData("XMLFiles", "XML File")]
    [InlineData("Status", "Status")]
    [InlineData("Album", "Album")]
    public void Splits_singularizes_and_capitalizes(string table, string expected) =>
        NamingRules.Label(table).ShouldBe(expected);

    [Fact]
    public void Proposes_the_table_name_as_a_synonym_only_when_it_differs()
    {
        NamingRules.Suggest("Customers").Value.Name!.Synonyms.ShouldBe(["Customers"]);
        NamingRules.Suggest("Album").Value.Name!.Synonyms.ShouldBeEmpty();
        NamingRules.Suggest("Album").Value.Name!.Description.ShouldBeNull();
    }
}
