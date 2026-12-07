using TablesToMeaning.Domain.Naming;

namespace TablesToMeaning.Domain.Tests;

public sealed class IriMinterTests
{
    [Theory]
    [InlineData("Order Details", "OrderDetails")]
    [InlineData("order_lines", "order_lines")]
    [InlineData("2024 sales", "_2024sales")]
    [InlineData("Prix (€)", "Prix")]
    [InlineData("***", "_")]
    public void Sanitize_keeps_only_turtle_safe_characters(string input, string expected) =>
        IriMinter.Sanitize(input).ShouldBe(expected);

    [Fact]
    public void Mints_class_data_property_and_object_property_names()
    {
        var minter = new IriMinter();

        var invoiceLine = minter.ForClass("InvoiceLine");

        invoiceLine.ShouldBe("InvoiceLine");
        minter.ForDataProperty(invoiceLine, "UnitPrice").ShouldBe("InvoiceLine.UnitPrice");
        minter.ForObjectProperty(invoiceLine, ["TrackId"]).ShouldBe("InvoiceLine.ref-TrackId");
        minter.ForObjectProperty(invoiceLine, ["A", "B"]).ShouldBe("InvoiceLine.ref-A-B");
    }

    [Fact]
    public void Disambiguates_names_that_collide_after_sanitizing()
    {
        var minter = new IriMinter();

        minter.ForClass("Order Details").ShouldBe("OrderDetails");
        minter.ForClass("OrderDetails").ShouldBe("OrderDetails_2");
        minter.ForClass("orderdetails").ShouldBe("orderdetails_3");
    }

    [Fact]
    public void Named_relationships_only_avoid_exact_collisions()
    {
        var minter = new IriMinter();
        minter.ForDataProperty("Employee", "ReportsTo").ShouldBe("Employee.ReportsTo");

        minter.ForNamedProperty("Employee", "reportsTo").ShouldBe("Employee.reportsTo");
        minter.ForNamedProperty("Employee", "ReportsTo").ShouldBe("Employee.ReportsTo_2");
    }
}
