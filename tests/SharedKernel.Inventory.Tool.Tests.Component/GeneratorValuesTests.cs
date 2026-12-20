using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the scalar rules of declarations and catalogs: what is one printable line, what is a label, a domain, a path and a flag.</summary>
public sealed class GeneratorValuesTests
{
    [Theory]
    [InlineData("[a, b]")]
    [InlineData("{a: b}")]
    [InlineData("\"\"")]
    [InlineData("\" padded\"")]
    [InlineData("\"tab\\there\"")]
    [InlineData("\"\\uFEFFmark\"")]
    [InlineData("!tag value")]
    [InlineData("&anchor value")]
    public void A_line_must_be_one_printable_untagged_scalar(string yaml)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(yaml);
        var node = YamlDocument.Read(yaml);

        // Act
        Action read = () => GeneratorValues.Line(node, "x");

        // Assert
        read.ShouldThrow<FormatException>();
    }

    [Fact]
    public void A_line_longer_than_the_limit_is_refused_and_one_at_the_limit_is_read()
    {
        // Act, Assert
        GeneratorValues.Line(YamlDocument.Read(new string('a', 512)), "x").Length.ShouldBe(512);
        Action read = () => GeneratorValues.Line(YamlDocument.Read(new string('a', 513)), "x");

        read.ShouldThrow<FormatException>();
    }

    [Theory]
    [InlineData("[a]")]
    [InlineData("\"   \"")]
    [InlineData("\"bell\\a\"")]
    [InlineData("\"\\uFEFF\"")]
    public void A_block_must_be_printable_text_that_is_not_blank(string yaml)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(yaml);
        var node = YamlDocument.Read(yaml);

        // Act
        Action read = () => GeneratorValues.Block(node, "x");

        // Assert
        read.ShouldThrow<FormatException>();
    }

    [Fact]
    public void A_block_may_hold_line_feeds()
    {
        // Act, Assert
        GeneratorValues.Block(YamlDocument.Read("\"a\\nb\""), "x").ShouldBe("a\nb");
    }

    [Theory]
    [InlineData("Upper")]
    [InlineData("-lead")]
    [InlineData("trail-")]
    [InlineData("a.b")]
    [InlineData("a_b")]
    public void A_label_is_a_lower_case_dns_label(string yaml)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(yaml);
        var node = YamlDocument.Read(yaml);

        // Act
        Action read = () => GeneratorValues.Label(node, "x");

        // Assert
        read.ShouldThrow<FormatException>();
    }

    [Theory]
    [InlineData("single")]
    [InlineData("Example.test")]
    [InlineData("a..test")]
    public void A_domain_has_at_least_two_lower_case_labels(string text)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(text);

        // Act
        Action read = () => GeneratorValues.Domain(text);

        // Assert
        read.ShouldThrow<FormatException>();
        GeneratorValues.Domain("a.example.test").ShouldBe("a.example.test");
        Action tooLong = () => GeneratorValues.Domain(string.Join('.', Enumerable.Repeat(new string('a', 60), 5)));
        tooLong.ShouldThrow<FormatException>();
    }

    [Theory]
    [InlineData("/absolute")]
    [InlineData("a/../b")]
    [InlineData("a//b")]
    [InlineData("a\\\\b")]
    public void A_path_is_repository_relative(string yaml)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(yaml);
        var node = YamlDocument.Read("\"" + yaml + "\"");

        // Act
        Action read = () => GeneratorValues.Path(node, "x");

        // Assert
        read.ShouldThrow<FormatException>();
    }

    [Theory]
    [InlineData("maybe")]
    [InlineData("\"true\"")]
    [InlineData("yes")]
    [InlineData("[true]")]
    public void A_flag_is_a_plain_true_or_false(string yaml)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(yaml);
        var node = YamlDocument.Read(yaml);

        // Act
        Action read = () => GeneratorValues.Flag(node, "x");

        // Assert
        read.ShouldThrow<FormatException>();
        GeneratorValues.Flag(YamlDocument.Read("false"), "x").ShouldBeFalse();
        GeneratorValues.Flag(YamlDocument.Read("true"), "x").ShouldBeTrue();
    }

    [Fact]
    public void An_identifier_holds_only_letters_digits_and_a_few_marks()
    {
        // Act, Assert
        GeneratorValues.Identifier(YamlDocument.Read("a-b_c.1"), "x").ShouldBe("a-b_c.1");
        Action read = () => GeneratorValues.Identifier(YamlDocument.Read("\"a b\""), "x");

        read.ShouldThrow<FormatException>();
    }

    [Fact]
    public void A_mapping_that_is_tagged_or_has_a_key_that_is_not_plain_text_is_refused()
    {
        // Arrange
        Action tagged = () => GeneratorMapping.Read(YamlDocument.Read("!x {a: 1}"), "m", [], ["a"]);
        Action complex = () => GeneratorMapping.Read(YamlDocument.Read("? [a]\n: 1\n"), "m", [], ["a"]);
        Action notList = () => GeneratorMapping.List(YamlDocument.Read("a: 1"), "l");
        Action notMapping = () => GeneratorMapping.Find(YamlDocument.Read("[a]"), "k");
        Action twice = () => GeneratorMapping.Find(YamlDocument.Read("k: 1\nk: 2\n"), "k");

        // Act, Assert
        tagged.ShouldThrow<FormatException>();
        complex.ShouldThrow<FormatException>();
        notList.ShouldThrow<FormatException>();
        notMapping.ShouldThrow<FormatException>();
        twice.ShouldThrow<FormatException>();
    }

    [Fact]
    public void An_unprintable_unknown_field_name_is_not_echoed()
    {
        // Act
        Action read = () => GeneratorMapping.Read(YamlDocument.Read("\"a b c\": 1"), "m", [], ["a"]);

        // Assert
        read.ShouldThrow<FormatException>().Message.ShouldContain("(unprintable)", StringComparison.Ordinal);
    }

    [Fact]
    public void A_long_or_tagged_value_or_key_is_refused_by_name()
    {
        // Arrange
        Action longName = () => GeneratorMapping.Read(YamlDocument.Read(new string('k', 60) + ": 1"), "m", [], ["a"]);
        Action taggedKey = () => GeneratorMapping.Read(YamlDocument.Read("!x k: 1"), "m", [], ["k"]);
        Action taggedBlock = () => GeneratorValues.Block(YamlDocument.Read("!x text"), "x");
        Action longBlock = () => GeneratorValues.Block(YamlDocument.Read(new string('a', 4097)), "x");
        Action taggedFlag = () => GeneratorValues.Flag(YamlDocument.Read("!x true"), "x");

        // Act, Assert
        longName.ShouldThrow<FormatException>().Message.ShouldContain("(unprintable)", StringComparison.Ordinal);
        taggedKey.ShouldThrow<FormatException>();
        taggedBlock.ShouldThrow<FormatException>();
        longBlock.ShouldThrow<FormatException>();
        taggedFlag.ShouldThrow<FormatException>();
    }
}
