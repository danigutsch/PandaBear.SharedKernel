namespace SharedKernel.AI.Agents.Mcp.Tests.Unit;

/// <summary>Guards the value that shows whether a tool still looks like it did when it was granted.</summary>
public sealed class McpToolFingerprintTests
{
    [Fact]
    public void The_value_is_a_hash_of_64_digits_in_lower_case()
    {
        // Act
        var value = McpToolFingerprint.Of("search", "Searches.", Tools.Parse("{}"));

        // Assert
        value.Length.ShouldBe(64);
        value.All(static character => char.IsAsciiDigit(character) || character is >= 'a' and <= 'f').ShouldBeTrue();
    }

    [Fact]
    public void The_order_of_properties_and_white_space_do_not_count()
    {
        // Arrange
        var one = Tools.Parse("""{"type":"object","properties":{"a":{"type":"string"},"b":{"type":"integer"}}}""");
        var other = Tools.Parse("""
            { "properties": { "b": { "type": "integer" }, "a": { "type": "string" } },
              "type": "object" }
            """);

        // Act
        var same = McpToolFingerprint.Of("search", "Searches.", one) == McpToolFingerprint.Of("search", "Searches.", other);

        // Assert
        same.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Search", "Searches.", "{}")]
    [InlineData("search", "Searches!", "{}")]
    [InlineData("search", "Searches.", """{"type":"object"}""")]
    [InlineData("search", "Searches.", "[]")]
    [InlineData("search", "Searches.", "null")]
    [InlineData("searchSearches.", "", "{}")]
    [InlineData("search", "", "\"Searches.\"")]
    public void Every_part_that_a_model_reads_changes_the_value(string name, string description, string schema)
    {
        // Arrange
        var original = McpToolFingerprint.Of("search", "Searches.", Tools.Parse("{}"));

        // Act
        var changed = McpToolFingerprint.Of(name, description, Tools.Parse(schema));

        // Assert
        changed.ShouldNotBe(original);
    }

    [Theory]
    [InlineData("""{"enum":["a","b"]}""", """{"enum":["b","a"]}""")]
    [InlineData("""{"a":{"b":1}}""", """{"a":{"b":2}}""")]
    [InlineData("""{"a":true}""", """{"a":false}""")]
    [InlineData("""{"a":1}""", """{"a":"1"}""")]
    public void The_order_of_a_list_and_every_value_count(string one, string other)
    {
        // Act
        var same = McpToolFingerprint.Of("search", "Searches.", Tools.Parse(one)) == McpToolFingerprint.Of("search", "Searches.", Tools.Parse(other));

        // Assert
        same.ShouldBeFalse();
    }

    [Fact]
    public void A_schema_that_was_never_set_counts_as_null()
    {
        // Act
        var unset = McpToolFingerprint.Of("search", "Searches.", default);

        // Assert
        unset.ShouldBe(McpToolFingerprint.Of("search", "Searches.", Tools.Parse("null")));
    }
}
