using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.ConfigurationFiles.Tests.Unit;

/// <summary>Checks block configuration semantics and original source locations.</summary>
public sealed class YamlDocumentTests
{
    [Theory]
    [InlineData("|", "a\nb\n")]
    [InlineData("|-", "a\nb")]
    [InlineData("|2+", "a\nb\n\n")]
    [InlineData(">+2", "a b\n\n")]
    [InlineData(">-", "a b")]
    public void Block_scalar_chomping_preserves_the_next_mapping_entry(string header, string expected)
    {
        // Arrange
        var source = $"---\r\nmessage: {header} # comment\r\n  a\r\n  b\r\n\r\nnext: []\r\n...\r\n";

        // Act
        var entries = YamlDocument.Read(source).Entries;

        // Assert
        entries.Count.ShouldBe(2);
        entries[0].Value.Text.ShouldBe(expected);
        source[entries[1].Key.Start..entries[1].Key.End].ShouldBe("next");
        entries[1].Value.IsFlow.ShouldBeTrue();
    }

    [Fact]
    public void Folded_blocks_keep_paragraphs_and_more_indented_text()
    {
        // Arrange
        const string input = "v: >-\n  a\n\n  b\n    code\n  c";

        // Act
        var text = YamlDocument.Read(input).Entries[0].Value.Text;

        // Assert
        text.ShouldBe("a\nb\n  code\nc");
    }

    [Fact]
    public void Preserves_compact_collections_indentless_sequences_and_explicit_empty_values()
    {
        // Arrange
        const string input = "\uFEFF# comment\rservices:\r- id: one\r  ports: [80]\r-\r  - two\rnext: # empty\r";

        // Act
        var site = YamlDocument.Read(input);
        var items = site.Entries[0].Value.Items;

        // Assert
        items[0].Entries[0].Value.Text.ShouldBe("one");
        items[0].Entries[1].Value.Items[0].Text.ShouldBe("80");
        items[1].Items[0].Text.ShouldBe("two");
        site.Entries[1].Value.IsPlain.ShouldBeTrue();
        site.Entries[1].Value.Text.ShouldBeEmpty();
    }

    [Fact]
    public void Distinguishes_mapping_key_properties_from_collection_properties()
    {
        // Arrange
        const string input = "- &key name: value\n  port: 80\n- &mapping\n  name: value";

        // Act
        var members = YamlDocument.Read(input).Items;

        // Assert
        members.Count.ShouldBe(2);
        members[0].Anchor.ShouldBeNull();
        members[0].Entries[0].Key.Anchor.ShouldBe("key");
        members[0].Entries[1].Key.Text.ShouldBe("port");
        members[1].Anchor.ShouldBe("mapping");
        members[1].Entries[0].Key.Anchor.ShouldBeNull();
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("{", "}")]
    [InlineData("[", "]")]
    public void Implicit_mapping_keys_count_unicode_characters_before_the_colon(string prefix, string suffix)
    {
        // Arrange
        var key = string.Concat(Enumerable.Repeat("🌍", 1024));
        var accepted = prefix + key + ": value" + suffix;
        var tooLong = prefix + key + " : value" + suffix;

        // Act
        var parsed = YamlDocument.Read(accepted);
        Action oversized = () => YamlDocument.Read(tooLong);

        // Assert
        var mapping = parsed.Kind == YamlValueKind.Sequence ? parsed.Items[0] : parsed;
        mapping.Entries[0].Key.Text.ShouldBe(key);
        oversized.ShouldThrow<FormatException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("# empty")]
    [InlineData("--- key: value")]
    [InlineData("--- - item")]
    [InlineData("{key\n: value}")]
    [InlineData("[key\n: value]")]
    [InlineData("&anchor - item")]
    [InlineData("|\nunindented")]
    [InlineData("---\n---\nx: a")]
    [InlineData("x: >00\n text")]
    [InlineData("x: |+-\n text")]
    [InlineData("x: | unexpected\n text")]
    [InlineData("x: |\n    \n  text")]
    [InlineData("x: [] other")]
    [InlineData("x: []#comment")]
    [InlineData("x: 1\n...\ny: 2")]
    [InlineData("x:\n\ta: 1")]
    [InlineData("x: 1\n\0field: value")]
    [InlineData("x: before\u0007after")]
    [InlineData("x: before\u0085after")]
    [InlineData("x: before\u007Fafter")]
    [InlineData("x: before\uFFFEafter")]
    [InlineData("\"first: text\n second\": value")]
    public void Refuses_ambiguous_or_malformed_documents(string source)
    {
        // Act
        Action read = () => YamlDocument.Read(source);

        // Assert
        read.ShouldThrow<FormatException>();
    }

    [Fact]
    public void Preserves_supplementary_characters_and_refuses_unpaired_surrogates()
    {
        // Arrange
        var invalid = new string(['x', (char)0xd800]);

        // Act
        var parsed = YamlDocument.Read("planet: 🌍");
        Action malformed = () => YamlDocument.Read(invalid);

        // Assert
        parsed.Entries[0].Value.Text.ShouldBe("🌍");
        malformed.ShouldThrow<FormatException>();
    }

    [Fact]
    public void Enforces_source_and_nesting_limits()
    {
        // Arrange
        var large = new string('a', 1_048_577);

        // Act
        Action missing = () => YamlDocument.Read(null!);
        Action shallow = () => YamlDocument.Read("a", 0);
        Action deep = () => YamlDocument.Read("a", 129);
        Action oversized = () => YamlDocument.Read(large);
        Action nested = () => YamlDocument.Read("a:\n  b:\n    c: d", 1);

        // Assert
        missing.ShouldThrow<ArgumentNullException>();
        shallow.ShouldThrow<ArgumentOutOfRangeException>();
        deep.ShouldThrow<ArgumentOutOfRangeException>();
        oversized.ShouldThrow<FormatException>();
        nested.ShouldThrow<FormatException>();
    }
}
