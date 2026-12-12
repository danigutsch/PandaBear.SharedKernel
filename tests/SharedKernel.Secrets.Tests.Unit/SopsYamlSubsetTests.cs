using System.Text.Json.Nodes;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Pins the JSON that the <c>sops</c> block of a YAML file turns into, and the block text that is refused.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class SopsYamlSubsetTests
{
    [Fact]
    public void A_file_as_sops_writes_it_becomes_the_sops_object_in_source_order_with_the_data_lines_apart()
    {
        // Arrange
        var yaml = SopsSamples.Yaml([TestRecipients.First]);
        var expected = new JsonObject
        {
            ["sops"] = new JsonObject
            {
                ["kms"] = new JsonArray(),
                ["gcp_kms"] = new JsonArray(),
                ["azure_kv"] = new JsonArray(),
                ["hc_vault"] = new JsonArray(),
                ["age"] = new JsonArray(new JsonObject { ["recipient"] = TestRecipients.First, ["enc"] = AgeEnvelopes.For(TestRecipients.First).TrimEnd('\n') }),
                ["lastmodified"] = "2026-11-09T17:36:17Z",
                ["mac"] = SopsSamples.Encrypted,
                ["pgp"] = new JsonArray(),
                ["unencrypted_suffix"] = "_unencrypted",
                ["version"] = "3.13.0",
            },
        };

        // Act
        var (json, dataLines) = SopsYamlSubset.Read(yaml).ShouldNotBeNull();

        // Assert
        CanonicalJson.Of(json).ShouldBe(expected.ToJsonString());
        dataLines.ShouldBe(["db:", $"    password: {SopsSamples.Encrypted}", "list:", $"    - {SopsSamples.Encrypted}"]);
    }

    [Theory]
    [InlineData("a: 1", "a", "\"1\"")]
    [InlineData("a: true", "a", "\"true\"")]
    [InlineData("a: Null", "a", "\"Null\"")]
    [InlineData("a: null", "a", "null")]
    [InlineData("a: ~", "a", "null")]
    [InlineData("a:", "a", "null")]
    [InlineData("a: \"\"", "a", "\"\"")]
    [InlineData("a: ''", "a", "\"\"")]
    [InlineData("a: 'x # y'", "a", "\"x # y\"")]
    [InlineData("a: \"x: y\"", "a", "\"x: y\"")]
    [InlineData("a: x#y", "a", "\"x#y\"")]
    [InlineData("a: it's", "a", "\"it's\"")]
    [InlineData("a: https://v:8200/x", "a", "\"https://v:8200/x\"")]
    [InlineData("a:   spaced   out   ", "a", "\"spaced   out\"")]
    [InlineData("a: []", "a", "[]")]
    [InlineData("a: {}", "a", "{}")]
    [InlineData("\"a\": x", "a", "\"x\"")]
    [InlineData("'a' : x", "a", "\"x\"")]
    [InlineData("a:b: x", "a:b", "\"x\"")]
    public void Scalars_keep_their_text_and_only_null_spellings_and_empty_values_become_null(string line, string key, string value)
    {
        // Arrange
        var expected = $"{{\"sops\":{{\"{key}\":{value}}}}}";

        // Act
        var (json, _) = SopsYamlSubset.Read($"sops:\n    {line}\n").ShouldNotBeNull();

        // Assert
        CanonicalJson.Of(json).ShouldBe(CanonicalJson.Of(expected));
    }

    [Theory]
    [InlineData("|")]
    [InlineData("|-")]
    [InlineData("|+")]
    public void A_literal_block_keeps_its_lines_without_indentation_or_a_final_line_break(string header)
    {
        // Arrange
        var yaml = $"sops:\n    enc: {header}\n        one\n          two  \n\n        #\n        three\n    next: x\n";

        // Act
        var (json, _) = SopsYamlSubset.Read(yaml).ShouldNotBeNull();

        // Assert
        CanonicalJson.Of(json).ShouldBe(CanonicalJson.Of("{\"sops\":{\"enc\":\"one\\ntwo\\nthree\",\"next\":\"x\"}}"));
    }

    [Fact]
    public void A_literal_block_with_no_lines_is_empty_text()
    {
        // Act
        var (json, _) = SopsYamlSubset.Read("sops:\n    enc: |\n    next: x\n").ShouldNotBeNull();

        // Assert
        CanonicalJson.Of(json).ShouldBe(CanonicalJson.Of("{\"sops\":{\"enc\":\"\",\"next\":\"x\"}}"));
    }

    [Fact]
    public void Blank_lines_and_empty_comment_markers_inside_the_block_are_skipped()
    {
        // Act
        var (json, _) = SopsYamlSubset.Read("sops:\n\n    a: x\n    #\n  \n    b:\n        - y\n").ShouldNotBeNull();

        // Assert
        CanonicalJson.Of(json).ShouldBe(CanonicalJson.Of("{\"sops\":{\"a\":\"x\",\"b\":[\"y\"]}}"));
    }

    [Fact]
    public void Sequences_hold_scalars_compact_mappings_and_blocks_on_the_following_lines()
    {
        // Arrange
        const string yaml = "sops:\n    list:\n    - one\n    -   k: v\n        l: w\n    -\n        - nested\n    -\n        m: n\n    flat:\n        - 'q'\n";

        // Act
        var (json, _) = SopsYamlSubset.Read(yaml).ShouldNotBeNull();

        // Assert
        CanonicalJson.Of(json).ShouldBe(CanonicalJson.Of("{\"sops\":{\"list\":[\"one\",{\"k\":\"v\",\"l\":\"w\"},[\"nested\"],{\"m\":\"n\"}],\"flat\":[\"q\"]}}"));
    }

    [Fact]
    public void Windows_line_endings_read_as_line_feeds()
    {
        // Act
        var (json, dataLines) = SopsYamlSubset.Read("d: x\r\nsops:\r\n    enc: |\r\n        one\r\n        two\r\n    v: y\r\n").ShouldNotBeNull();

        // Assert
        CanonicalJson.Of(json).ShouldBe(CanonicalJson.Of("{\"sops\":{\"enc\":\"one\\ntwo\",\"v\":\"y\"}}"));
        dataLines.ShouldBe(["d: x"]);
    }

    [Fact]
    public void A_comment_at_the_first_column_ends_the_block_and_the_rest_reads_as_data()
    {
        // Act
        var (json, dataLines) = SopsYamlSubset.Read("sops:\n    a: x\n# note\n    b: y\n").ShouldNotBeNull();

        // Assert
        CanonicalJson.Of(json).ShouldBe(CanonicalJson.Of("{\"sops\":{\"a\":\"x\"}}"));
        dataLines.ShouldBe(["# note", "    b: y", string.Empty]);
    }

    [Fact]
    public void Collections_sixteen_levels_below_the_block_are_read()
    {
        // Act
        var result = SopsYamlSubset.Read(SopsSamples.NestedBlock(16));

        // Assert
        result.ShouldNotBeNull();
    }

    [Fact]
    public void Collections_seventeen_levels_below_the_block_are_refused()
    {
        // Act
        var result = SopsYamlSubset.Read(SopsSamples.NestedBlock(17));

        // Assert
        result.ShouldBeNull();
    }

    [Theory]
    [InlineData("    ? a: x\n")]
    [InlineData("    &x a: x\n")]
    [InlineData("    *x : x\n")]
    [InlineData("    %a: x\n")]
    [InlineData("    |a: x\n")]
    [InlineData("    ,a: x\n")]
    [InlineData("    a #b: x\n")]
    [InlineData("    a: b: c\n")]
    [InlineData("    a: ,x\n")]
    [InlineData("    a: ]x\n")]
    [InlineData("    a: -\n")]
    [InlineData("    a: - x\n")]
    [InlineData("    a:\n        - - x\n")]
    [InlineData("    a: x\ty\n")]
    [InlineData("    a:\tx\n")]
    [InlineData("    a: x\u0001\n")]
    [InlineData("    a: |\n          one\n        two\n")]
    [InlineData("    a: !t x\n")]
    [InlineData("    !t a: x\n")]
    public void YAML_that_reads_differently_from_its_lines_one_by_one_is_refused(string block)
    {
        // Act
        var result = SopsYamlSubset.Read("sops:\n" + block);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void Block_lines_without_a_final_line_feed_are_read()
    {
        // Act
        var json = SopsYamlBlock.ToJson("    a: x\n    b: |");

        // Assert
        CanonicalJson.Of(json.ShouldNotBeNull()).ShouldBe(CanonicalJson.Of("{\"sops\":{\"a\":\"x\",\"b\":\"\"}}"));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    public void An_empty_flow_collection_in_a_sequence_may_have_trailing_spaces_like_any_other_value(string empty)
    {
        // Act
        var (json, _) = SopsYamlSubset.Read($"sops:\n    a:\n        - {empty}  \n").ShouldNotBeNull();

        // Assert
        CanonicalJson.Of(json).ShouldBe(CanonicalJson.Of($"{{\"sops\":{{\"a\":[{empty}]}}}}"));
    }

    [Theory]
    [InlineData("    a: |2\n        x\n")]
    [InlineData("    a: |-2\n        x\n")]
    [InlineData("    a: >\n        x\n")]
    [InlineData("    a: | # note\n        x\n")]
    [InlineData("    a: 'it''s'\n")]
    [InlineData("    a: \"x\\\"y\"\n")]
    [InlineData("    a: \"x\\ty\"\n")]
    [InlineData("    a: \"x\" y\n")]
    [InlineData("    a: 'x' # note\n")]
    [InlineData("    a: x # note\n")]
    [InlineData("    a: x #\n")]
    [InlineData("    a: # note\n        b: x\n")]
    [InlineData("    a:\n        - # note\n")]
    [InlineData("    a: [ ]\n")]
    [InlineData("    a: { }\n")]
    [InlineData("    a: [x]\n")]
    [InlineData("    a: {b: x}\n")]
    [InlineData("    a: *ref\n")]
    [InlineData("    a: &ref x\n")]
    [InlineData("    a: \"x\n        y\"\n")]
    [InlineData("    a: x\n        y\n")]
    [InlineData("    a:\n        x\n")]
    [InlineData("    a:\n        []\n")]
    [InlineData("    a:\n        |\n        x\n")]
    [InlineData("    a:\n        -\n")]
    [InlineData("    a:\n        - x\n        -\n")]
    [InlineData("    a: x\n    a: y\n")]
    [InlineData("    a:\n        - b: x\n          b: y\n")]
    [InlineData("    a:\n        b: x\n      c: y\n")]
    [InlineData("    a:\n        b: x\n            c: y\n")]
    [InlineData("    \"a\"b: x\n")]
    [InlineData("    \"a\\\"\": x\n")]
    [InlineData("    'a''': x\n")]
    [InlineData("    [a]: x\n")]
    [InlineData("    {a: b}: x\n")]
    [InlineData("    : x\n")]
    [InlineData("    a\n")]
    [InlineData("    a: %x\n")]
    [InlineData("    a: @x\n")]
    [InlineData("    a: `x\n")]
    [InlineData("    a: 'x\n")]
    [InlineData("    # note\n    a: x\n")]
    public void Block_text_outside_the_subset_is_refused(string block)
    {
        // Act
        var result = SopsYamlSubset.Read("sops:\n" + block);

        // Assert
        result.ShouldBeNull();
    }
}
