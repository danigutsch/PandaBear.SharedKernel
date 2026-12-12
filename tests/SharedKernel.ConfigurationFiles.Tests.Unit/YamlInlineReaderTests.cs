using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.ConfigurationFiles.Tests.Unit;

/// <summary>Exercises the native inline syntax used by site documents and variable templates.</summary>
public sealed class YamlInlineReaderTests
{
    [Theory]
    [InlineData("ordinary words  # comment", "ordinary words")]
    [InlineData("https://example.test/a#fragment", "https://example.test/a#fragment")]
    [InlineData("-not-a-list", "-not-a-list")]
    [InlineData("a value\n   continued\n   twice  \nnext: field", "a value continued twice")]
    [InlineData("a value\r\n\r\n  preserved", "a value\npreserved")]
    [InlineData("'it''s a value'", "it's a value")]
    [InlineData("'a  \n  b\n\n  c'", "a b\nc")]
    [InlineData("\"a  \n  b\n\n\n c\"", "a b\n\nc")]
    [InlineData("\"a    \\\n    b\"", "a    b")]
    [InlineData("\"a\\\n\n  b\"", "a\nb")]
    [InlineData("\"α\\x20\\u03B2\\U0001F642\\\"\\\\\"", "α β🙂\"\\")]
    [InlineData("\"\\0\\a\\b\\t\\n\\v\\f\\r\\e\\ \\/\\N\\_\\L\\P\"", "\0\a\b\t\n\v\f\r\u001b /\u0085\u00a0\u2028\u2029")]
    public void Reads_native_scalar_text(string source, string expected)
    {
        // Arrange
        var cursor = 0;

        // Act
        var node = new YamlInlineReader(source, 32).Read(ref cursor, 0, 0);

        // Assert
        node.Kind.ShouldBe(YamlValueKind.Scalar);
        node.Text.ShouldBe(expected);
        node.End.ShouldBe(cursor);
    }

    [Theory]
    [InlineData("k: v", 1)]
    [InlineData("http://host:42 : v", 14)]
    [InlineData("'quoted key': v", 12)]
    [InlineData("a\nnext: v", 1)]
    public void Preserves_the_block_key_boundary(string source, int end)
    {
        // Arrange
        var position = 0;

        // Act
        var value = new YamlInlineReader(source, 32).Read(ref position, 0, 0, key: true);

        // Assert
        value.End.ShouldBe(end);
        position.ShouldBe(end);
    }

    [Theory]
    [InlineData("'unfinished")]
    [InlineData("\"bad\\q\"")]
    [InlineData("\"bad\\uD800\"")]
    [InlineData("\"bad\\U00110000\"")]
    [InlineData("\"bad\\xG0\"")]
    [InlineData("\"bad\\u12\"")]
    [InlineData("\"bad\\")]
    [InlineData("'[open\n---\nx]'")]
    [InlineData("[value,\n---\nnext]")]
    [InlineData("{\"a\n b\": x}")]
    [InlineData("[\"a\n b\": x]")]
    [InlineData("[incomplete,")]
    [InlineData("[\"value\"#comment] ")]
    [InlineData("[!tag !second value]")]
    [InlineData("[a,,b]")]
    [InlineData("[a, b}")]
    [InlineData("{a: [b]")]
    [InlineData("{a: b, ,}")]
    [InlineData("[a #comment\n b]")]
    [InlineData("[a, %unknown]")]
    [InlineData("*")]
    [InlineData("!custom *alias")]
    public void Rejects_invalid_inline_syntax(string source)
    {
        // Arrange
        var position = 0;

        // Act
        Action read = () => new YamlInlineReader(source, 32).Read(ref position, 0, 0);

        // Assert
        read.ShouldThrow<FormatException>();
    }

    [Fact]
    public void Preserves_nested_flow_nodes_properties_and_source_spans()
    {
        // Arrange
        const string source = "  {a: [1, &base {x: 'one'}, *base,],\n # separate\n b: !site/address [lab, lan], } # trailing";
        var position = 2;

        // Act
        var node = new YamlInlineReader(source, 32).Read(ref position, 0, 0);

        // Assert
        node.Start.ShouldBe(2);
        node.End.ShouldBe(source.IndexOf(" # trailing", StringComparison.Ordinal));
        node.IsFlow.ShouldBeTrue();
        var list = node.Entries[0].Value.Items;
        list[0].IsPlain.ShouldBeTrue();
        list[1].Anchor.ShouldBe("base");
        source[list[1].Start..list[1].End].ShouldBe("&base {x: 'one'}");
        list[2].Kind.ShouldBe(YamlValueKind.Alias);
        list[2].Text.ShouldBe("base");
        node.Entries[1].Value.Tag.ShouldBe("!site/address");
    }

    [Fact]
    public void Reads_empty_collections_missing_values_and_compact_pairs()
    {
        // Arrange
        const string source = "[{}, [], {none, empty: , \"host\":\"x\"}, ref: known, x:y]";
        var position = 0;

        // Act
        var items = new YamlInlineReader(source, 32).Read(ref position, 0, 0).Items;

        // Assert
        items[0].Entries.ShouldBeEmpty();
        items[1].Items.ShouldBeEmpty();
        items[2].Entries.Select(entry => entry.Value.Text).ShouldBe([string.Empty, string.Empty, "x"]);
        items[3].Entries.ShouldHaveSingleItem().Value.Text.ShouldBe("known");
        items[4].Text.ShouldBe("x:y");
    }

    [Theory]
    [InlineData("[atom: ]", 1)]
    [InlineData("[[key]: value]", 2)]
    [InlineData("[{a: b}: value]", 2)]
    public void Counts_compact_mapping_keys_toward_the_depth_limit(string source, int maximumDepth)
    {
        // Arrange
        var position = 0;

        // Act
        Action read = () => new YamlInlineReader(source, maximumDepth).Read(ref position, 0, 0);

        // Assert
        read.ShouldThrow<FormatException>();
    }

    [Fact]
    public void Bounds_recursive_flow_collections()
    {
        // Arrange
        var cursor = 0;
        var nestedCursor = 0;

        // Act
        var value = new YamlInlineReader("[[x]]", 2).Read(ref cursor, 0, 0);
        Action read = () => new YamlInlineReader("[[[x]]]", 2).Read(ref nestedCursor, 0, 0);

        // Assert
        value.Items.ShouldHaveSingleItem().Items.ShouldHaveSingleItem().Text.ShouldBe("x");
        read.ShouldThrow<FormatException>();
    }
}
