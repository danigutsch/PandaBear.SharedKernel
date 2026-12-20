using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how declarations and observations are read into untyped nodes, and the questions that the checks ask of them.</summary>
public sealed class PolicyNodesTests
{
    [Fact]
    public void Plain_scalars_become_booleans_numbers_or_null_and_quoted_scalars_stay_text()
    {
        // Act
        var root = PolicyNodes.FromYaml("a: true\nb: False\nc: FALSE\nd: ~\ne:\nf: 12\ng: \"12\"\nh: 1234567890123456\ni: x\nj: TRUE\nk: Null\nl: -4\n")!.AsObject();

        // Assert
        PolicyNodes.Kind(root["a"]).ShouldBe(JsonValueKind.True);
        PolicyNodes.Kind(root["b"]).ShouldBe(JsonValueKind.False);
        PolicyNodes.Kind(root["c"]).ShouldBe(JsonValueKind.False);
        PolicyNodes.Kind(root["d"]).ShouldBe(JsonValueKind.Null);
        PolicyNodes.Kind(root["e"]).ShouldBe(JsonValueKind.Null);
        PolicyNodes.Kind(root["f"]).ShouldBe(JsonValueKind.Number);
        PolicyNodes.Kind(root["g"]).ShouldBe(JsonValueKind.String);
        PolicyNodes.Kind(root["h"]).ShouldBe(JsonValueKind.String);
        PolicyNodes.Kind(root["j"]).ShouldBe(JsonValueKind.True);
        PolicyNodes.Kind(root["k"]).ShouldBe(JsonValueKind.Null);
        PolicyNodes.Number(root["l"]).ShouldBe(-4);
        PolicyNodes.Text(root["i"]).ShouldBe("x");
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("null", false)]
    [InlineData("0", false)]
    [InlineData("0.5", true)]
    [InlineData("7", true)]
    [InlineData("\"\"", false)]
    [InlineData("\"x\"", true)]
    [InlineData("[]", false)]
    [InlineData("[0]", true)]
    [InlineData("{}", false)]
    [InlineData("{\"a\": 1}", true)]
    public void A_value_is_truthy_as_a_condition_reads_it(string json, bool expected)
    {
        // Act
        ArgumentNullException.ThrowIfNull(json);

        // Assert
        PolicyNodes.Truthy(JsonNode.Parse(json)).ShouldBe(expected);
    }

    [Theory]
    [InlineData("null", "null")]
    [InlineData("true", "true")]
    [InlineData("false", "false")]
    [InlineData("\"x\"", "x")]
    [InlineData("5", "5")]
    [InlineData("[1]", "[1]")]
    public void A_value_is_compared_as_its_JSON_text(string json, string expected)
    {
        // Act
        ArgumentNullException.ThrowIfNull(json);

        // Assert
        PolicyNodes.ComparableText(JsonNode.Parse(json)).ShouldBe(expected);
    }

    [Fact]
    public void A_long_value_is_shortened_and_a_missing_one_is_null()
    {
        // Act, Assert
        PolicyNodes.Brief(JsonValue.Create(new string('x', 100))).Length.ShouldBe(60);
        PolicyNodes.Brief(null).ShouldBe("null");
        PolicyNodes.Number(JsonNode.Parse("1.5")).ShouldBe(1.5);
        PolicyNodes.Number(JsonValue.Create("x")).ShouldBe(0);
        PolicyNodes.Stated(JsonValue.Create(" ")).ShouldBeFalse();
    }

    [Fact]
    public void A_missing_or_unknown_name_is_named_in_the_refusal()
    {
        // Arrange
        var owner = JsonNode.Parse("""{"a": 1, "z": 2}""")!.AsObject();
        Action missing = () => PolicyNodes.Exact(owner, "An owner", ["b"], ["a", "z"]);
        Action unknown = () => PolicyNodes.Exact(owner, "An owner", [], ["a"]);
        Action invalid = () => PolicyNodes.FromJson([0x7B]);

        // Act, Assert
        missing.ShouldThrow<FormatException>().Message.ShouldBe("An owner lacks 'b'.");
        unknown.ShouldThrow<FormatException>().Message.ShouldBe("An owner has the unknown name 'z'.");
        invalid.ShouldThrow<FormatException>().Message.ShouldBe("The file is not JSON with unique property names.");
    }
}
