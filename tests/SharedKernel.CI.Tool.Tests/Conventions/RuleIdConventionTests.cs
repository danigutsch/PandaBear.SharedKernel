using SharedKernel.CodeAnalysis;

namespace SharedKernel.CI.Tool.Tests.Conventions;

/// <summary>Guards the rule constants that suppressions use: each names its own value, and every rule that SharedKernel ships has one.</summary>
[TestScope(TestScope.Architecture)]
public sealed class RuleIdConventionTests
{
    [Fact]
    public void Every_rule_constant_is_named_after_the_identifier_it_holds()
    {
        // Act
        var constants = RuleIdSources.Constants(typeof(RuleIds));

        // Assert
        constants.Count.ShouldBeGreaterThanOrEqualTo(500, "the scan must find the constants it guards");
        constants.Where(static constant => constant.Key != constant.Value).ShouldBeEmpty();
    }

    [Fact]
    public void Every_shipped_rule_has_a_constant_and_a_category_constant()
    {
        // Arrange
        var ids = RuleIdSources.Constants(typeof(RuleIds));
        var categories = RuleIdSources.Constants(typeof(RuleCategories)).Values.ToHashSet(StringComparer.Ordinal);

        // Act
        var rules = RuleIdSources.ShippedRules();

        // Assert
        rules.Count.ShouldBeGreaterThanOrEqualTo(100, "the scan must find the rules it guards");
        rules.Where(rule => !ids.ContainsKey(rule.Id)).ShouldBeEmpty();
        rules.Where(rule => !categories.Contains(rule.Category)).ShouldBeEmpty();
    }

    [Fact]
    public void Every_library_constant_names_a_shipped_rule()
    {
        // Arrange
        var shipped = RuleIdSources.ShippedRules().Select(static rule => rule.Id).ToHashSet(StringComparer.Ordinal);

        // Act
        var constants = RuleIdSources.Constants(typeof(RuleIds)).Keys.Where(static id => id.StartsWith("SK", StringComparison.Ordinal));

        // Assert
        constants.Where(id => !shipped.Contains(id)).ShouldBeEmpty();
    }
}
