using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.ConfigurationFiles.Tests.Unit;

/// <summary>Exercises bounded, syntax-preserving resolution for native YAML data consumers.</summary>
public sealed class YamlAliasResolutionTests
{
    [Fact]
    public void Earlier_values_are_shared_and_reused_anchor_names_bind_in_source_order()
    {
        // Arrange
        var syntax = YamlDocument.Read("[&a !unit old, *a, &a [*a], *a, {copy: *a}]");

        // Act
        var values = YamlDocument.ResolveAliases(syntax).Items;

        // Assert
        values[0].Text.ShouldBe("old");
        values[0].Tag.ShouldBe("!unit");
        ReferenceEquals(values[0], values[1]).ShouldBeTrue();
        ReferenceEquals(values[0], values[2].Items[0]).ShouldBeTrue();
        ReferenceEquals(values[2], values[3]).ShouldBeTrue();
        ReferenceEquals(values[2], values[4].Entries[0].Value).ShouldBeTrue();
        syntax.Items[1].Kind.ShouldBe(YamlValueKind.Alias);
    }

    [Fact]
    public void Retains_native_merge_keys_and_duplicate_entries_for_consumer_policy()
    {
        // Arrange
        var syntax = YamlDocument.Read("original: &fields {active: true}\nconsumer: {<<: *fields, value: 1, value: 2}");

        // Act
        var resolved = YamlDocument.ResolveAliases(syntax);

        // Assert
        var source = resolved.Entries[0].Value;
        var inherited = resolved.Entries[1].Value.Entries;
        inherited.Select(pair => pair.Key.Text).ShouldBe(["<<", "value", "value"]);
        ReferenceEquals(source, inherited[0].Value).ShouldBeTrue();
    }

    [Theory]
    [InlineData("[*later, &later after]")]
    [InlineData("[&self [*self]]")]
    [InlineData("{x: *absent}")]
    public void Rejects_undefined_forward_and_recursive_references(string source)
    {
        // Arrange
        var syntax = YamlDocument.Read(source);

        // Act
        Action resolve = () => YamlDocument.ResolveAliases(syntax);

        // Assert
        resolve.ShouldThrow<FormatException>();
    }

    [Fact]
    public void Enforces_the_complete_logical_size_before_a_consumer_enumerates_it()
    {
        // Arrange
        var levels = Enumerable.Range(1, 21).Select(index => $"n{index}: &a{index} [*a{index - 1}, *a{index - 1}]");
        var syntax = YamlDocument.Read("n0: &a0 initial\n" + string.Join('\n', levels));

        // Act
        Action resolve = () => YamlDocument.ResolveAliases(syntax);

        // Assert
        resolve.ShouldThrow<FormatException>();
    }

    [Fact]
    public void Enforces_depth_after_an_alias_is_placed_inside_another_collection()
    {
        // Arrange
        var syntax = YamlDocument.Read("[&original [one], [[*original]]]", 5);

        // Act
        Action tooDeep = () => YamlDocument.ResolveAliases(syntax, 3);
        var result = YamlDocument.ResolveAliases(syntax, 4);

        // Assert
        tooDeep.ShouldThrow<FormatException>();
        result.Items[1].Items[0].Items[0].Items[0].Text.ShouldBe("one");
    }
}
