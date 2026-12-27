namespace SharedKernel.RuleDocumentation;

/// <summary>
/// Guards what a reader of a reported rule finds: a help link to the rule's section of a package README, and a table there with
/// its default severity. The file is compiled into the unit tests of every analyzer and source generator.
/// </summary>
public sealed class RuleDocumentationConventionTests
{
    [Fact]
    public void Every_released_rule_is_a_descriptor_the_scan_finds()
    {
        // Arrange
        var released = RuleDocumentationSources.ReleasedRuleIds();

        // Act
        var missing = released.Except(RuleDocumentationSources.Rules().Select(static rule => rule.Descriptor.Id), StringComparer.Ordinal).ToList();

        // Assert
        missing.ShouldBeEmpty(string.Join('\n', missing));
    }

    [Fact]
    public void Every_rule_links_to_its_section_of_a_package_readme()
    {
        // Arrange
        var rules = RuleDocumentationSources.Rules();

        // Act
        var unlinked = rules
            .Where(static rule => rule.LinkedProject() is not { } project || !RuleDocumentationSources.HasSection(project, rule.Descriptor.Id))
            .Select(static rule => $"{rule.Descriptor.Id} links to '{rule.Descriptor.HelpLinkUri}'")
            .ToList();

        // Assert
        unlinked.ShouldBeEmpty(string.Join('\n', unlinked));
    }

    [Fact]
    public void Every_rule_is_listed_with_its_default_severity_in_the_readme_it_links_to()
    {
        // Arrange
        var rules = RuleDocumentationSources.Rules();

        // Act
        var unlisted = rules
            .Where(static rule => rule.LinkedProject() is { } project && !RuleDocumentationSources.SeverityCells(project, rule.Descriptor.Id).Exists(rule.IsListedAs))
            .Select(static rule => $"{rule.LinkedProject()}: {rule.Descriptor.Id} must be listed as '{rule.SeverityCell}', found [{string.Join(", ", RuleDocumentationSources.SeverityCells(rule.LinkedProject()!, rule.Descriptor.Id))}]")
            .ToList();

        // Assert
        unlisted.ShouldBeEmpty(string.Join('\n', unlisted));
    }
}
