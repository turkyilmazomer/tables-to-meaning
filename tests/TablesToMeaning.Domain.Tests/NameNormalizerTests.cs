using TablesToMeaning.Domain.Naming;

namespace TablesToMeaning.Domain.Tests;

public sealed class NameNormalizerTests
{
    [Theory]
    [InlineData("customer_id", "customerid")]
    [InlineData("CustomerId", "customerid")]
    [InlineData("CUSTOMER ID", "customerid")]
    [InlineData("Order Details", "orderdetails")]
    public void Normalize_removes_separators_and_case(string input, string expected) =>
        NameNormalizer.Normalize(input).ShouldBe(expected);

    [Theory]
    [InlineData("customers", "customer")]
    [InlineData("categories", "category")]
    [InlineData("addresses", "address")]
    [InlineData("boxes", "box")]
    [InlineData("status", "status")]
    [InlineData("analysis", "analysis")]
    [InlineData("class", "class")]
    [InlineData("invoice", "invoice")]
    public void Singularize_applies_simple_suffix_rules(string input, string expected) =>
        NameNormalizer.Singularize(input).ShouldBe(expected);
}
