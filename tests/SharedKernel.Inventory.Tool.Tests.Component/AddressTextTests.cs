using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves which values are printed as addresses and which are hidden.</summary>
public sealed class AddressTextTests
{
    [Theory]
    [InlineData("192.0.2.1", "192.0.2.1")]
    [InlineData("192.0.2.1:80", "192.0.2.1:80")]
    [InlineData("[2001:db8::1]:80", "[2001:db8::1]:80")]
    [InlineData("[2001:db8::1]", "[2001:db8::1]")]
    [InlineData("2001:db8::1", "2001:db8::1")]
    [InlineData("*", "*")]
    [InlineData("localhost:8080", "localhost:8080")]
    [InlineData(":8080", ":8080")]
    [InlineData(" 192.0.2.1 ", "192.0.2.1")]
    [InlineData("", "<not an address>")]
    [InlineData("[]:80", "<not an address>")]
    [InlineData("[::1]:", "<not an address>")]
    [InlineData("192.0.2.1:8080808", "<not an address>")]
    [InlineData("192.0.2.1:80a", "<not an address>")]
    [InlineData("192.1", "<not an address>")]
    [InlineData("a:b", "<not an address>")]
    public void An_address_is_printed_and_anything_else_is_not(string text, string expected)
    {
        // Act
        ArgumentNullException.ThrowIfNull(text);

        // Assert
        AddressText.Of(text).ShouldBe(expected);
    }

    [Fact]
    public void A_list_is_printed_only_when_every_member_is_an_address()
    {
        // Act, Assert
        AddressText.List(JsonNode.Parse("""["0.0.0.0", " ::1 "]""")).ShouldBe("[0.0.0.0, ::1]");
        AddressText.List(JsonNode.Parse("""["0.0.0.0", 5]""")).ShouldBe("<not a list of addresses>");
        AddressText.List(JsonNode.Parse("\"0.0.0.0\"")).ShouldBe("<not a list of addresses>");
        AddressText.List(null).ShouldBe("<not a list of addresses>");
    }
}
