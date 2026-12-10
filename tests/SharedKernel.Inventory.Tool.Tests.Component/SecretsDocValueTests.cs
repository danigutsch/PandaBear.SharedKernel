using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins which YAML values the secrets document reader treats as set, false or empty.</summary>
public sealed class SecretsDocValueTests
{
    [Theory]
    [InlineData("false")]
    [InlineData("False")]
    [InlineData("FALSE")]
    [InlineData("no")]
    [InlineData("No")]
    [InlineData("NO")]
    [InlineData("off")]
    [InlineData("Off")]
    [InlineData("OFF")]
    [InlineData("null")]
    [InlineData("Null")]
    [InlineData("NULL")]
    [InlineData("~")]
    [InlineData("0")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("''")]
    public void Plain_false_words_and_empty_values_are_not_truthy(string value) => SecretsDocValueSamples.Truthy(value).ShouldBeFalse();

    [Theory]
    [InlineData("true")]
    [InlineData("yes")]
    [InlineData("on")]
    [InlineData("1")]
    [InlineData("'false'")]
    [InlineData("'null'")]
    [InlineData("'0'")]
    [InlineData("value")]
    [InlineData("[a]")]
    [InlineData("{a: b}")]
    public void Other_values_and_quoted_words_are_truthy(string value) => SecretsDocValueSamples.Truthy(value).ShouldBeTrue();

    [Fact]
    public void A_missing_value_is_not_truthy() => SecretsDocValue.IsTruthy(null).ShouldBeFalse();

    [Theory]
    [InlineData("false", true)]
    [InlineData("False", true)]
    [InlineData("FALSE", true)]
    [InlineData("no", true)]
    [InlineData("No", true)]
    [InlineData("NO", true)]
    [InlineData("off", true)]
    [InlineData("Off", true)]
    [InlineData("OFF", true)]
    [InlineData("null", false)]
    [InlineData("~", false)]
    [InlineData("0", false)]
    [InlineData("true", false)]
    [InlineData("'false'", false)]
    [InlineData("[false]", false)]
    public void Only_the_plain_boolean_false_words_are_false(string value, bool expected) => SecretsDocValueSamples.False(value).ShouldBe(expected);

    [Fact]
    public void A_missing_value_is_not_false() => SecretsDocValue.IsFalse(null).ShouldBeFalse();

    [Theory]
    [InlineData("null", "")]
    [InlineData("Null", "")]
    [InlineData("NULL", "")]
    [InlineData("~", "")]
    [InlineData("'null'", "null")]
    [InlineData("'~'", "~")]
    [InlineData("text", "text")]
    [InlineData("false", "false")]
    public void Text_reads_a_scalar_and_treats_only_plain_null_words_as_empty(string value, string expected) => SecretsDocValueSamples.Text(value).ShouldBe(expected);

    [Fact]
    public void A_missing_value_reads_as_empty() => SecretsDocValue.Text(null, "x").ShouldBe(string.Empty);

    [Theory]
    [InlineData("[a]")]
    [InlineData("{a: b}")]
    public void A_collection_is_refused_naming_the_field(string value)
    {
        Action read = () => SecretsDocValueSamples.Text(value);

        read.ShouldThrow<FormatException>().Message.ShouldBe("field is not a single value.");
    }

    [Fact]
    public void A_dotted_path_walks_nested_mappings_and_stops_at_anything_else()
    {
        var entry = SecretsDocValueSamples.Entry("a: {b: {c: deep}, s: scalar}");

        SecretsDocValue.Find(entry, "a.b.c")!.Text.ShouldBe("deep");
        SecretsDocValue.Find(entry, "a.b.x").ShouldBeNull();
        SecretsDocValue.Find(entry, "a.s.c").ShouldBeNull();
        SecretsDocValue.Find(entry, "x").ShouldBeNull();
        SecretsDocValue.Find(entry, "a")!.Kind.ShouldBe(YamlValueKind.Mapping);
    }
}
