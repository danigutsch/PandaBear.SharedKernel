using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how declared paths are read, written and followed.</summary>
public sealed class PolicyPathTests
{
    [Theory]
    [InlineData("""["a", 0, "b"]""", "a.0.b", "a[0].b", "ka/#0/kb")]
    [InlineData("""[0, "b"]""", "0.b", "[0].b", "#0/kb")]
    [InlineData("""["a", 1, 2]""", "a.1.2", "a[1][2]", "ka/#1/#2")]
    [InlineData("[]", "", "", "")]
    public void A_path_is_written_dotted_indexed_and_as_an_identity_that_tells_a_name_from_an_index(string json, string dotted, string indexed, string identity)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(json);

        // Act
        var steps = PolicyPath.Parse(JsonNode.Parse(json))!;

        // Assert
        PolicyPath.Dotted(steps).ShouldBe(dotted);
        PolicyPath.Indexed(steps).ShouldBe(indexed);
        PolicyPath.Identity(steps).ShouldBe(identity);
    }

    [Theory]
    [InlineData("\"a\"")]
    [InlineData("[true]")]
    [InlineData("[1.5]")]
    [InlineData("[-1]")]
    [InlineData("[3000000000]")]
    [InlineData("null")]
    public void Anything_but_a_list_of_names_and_whole_indexes_is_not_a_path(string json)
    {
        // Act
        ArgumentNullException.ThrowIfNull(json);

        // Assert
        PolicyPath.Parse(JsonNode.Parse(json)).ShouldBeNull();
    }

    [Fact]
    public void A_walk_reports_where_it_stopped()
    {
        // Act
        var root = JsonNode.Parse("""{"a": [{"b": 1}]}""");

        // Assert
        PolicyPath.Walk(root, PolicyPath.Parse(JsonNode.Parse("""["a", 0, "b"]"""))!).Error.ShouldBeNull();
        PolicyPath.Walk(root, PolicyPath.Parse(JsonNode.Parse("""[0]"""))!).Error.ShouldBe("expected list at <root>");
        PolicyPath.Walk(JsonNode.Parse("[1]"), PolicyPath.Parse(JsonNode.Parse("""["a"]"""))!).Error.ShouldBe("expected mapping at <root>");
        PolicyPath.Walk(root, PolicyPath.Parse(JsonNode.Parse("""["a", 1]"""))!).Error.ShouldBe("list index out of range at a.1");
        PolicyPath.Walk(root, PolicyPath.Parse(JsonNode.Parse("""["a", 0, "c"]"""))!).Error.ShouldBe("missing key at a.0.c");
    }
}
