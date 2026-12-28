namespace SharedKernel.Blazor.Tests;

/// <summary>Tests the opt-in stylesheets that the package ships as static web assets.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class StylesheetTests
{
    [Theory]
    [InlineData(Stylesheets.Components)]
    [InlineData(Stylesheets.Admin)]
    public void The_readme_documents_the_path_of_each_stylesheet(string name)
    {
        // Act
        var readme = File.ReadAllText(Path.Combine(Stylesheets.ProjectDirectory(), "README.md"));

        // Assert
        readme.ShouldContain("_content/PandaBear.SharedKernel.Blazor/" + name, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Stylesheets.Components, "sharedkernel.components")]
    [InlineData(Stylesheets.Admin, "sharedkernel.base")]
    public void Every_rule_is_inside_a_layer_of_the_package_so_an_app_rule_wins(string name, string layer)
    {
        // Arrange
        var css = Stylesheets.Read(name);

        // Act
        var topLevel = Stylesheets.TopLevel(css);

        // Assert
        topLevel.ShouldBe(["@layer sharedkernel.base, sharedkernel.components", "@layer " + layer]);
        css.ShouldNotContain("!important", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Stylesheets.Components)]
    [InlineData(Stylesheets.Admin)]
    public void Every_width_limit_comes_from_the_page_or_the_form_width_token(string name)
    {
        // Act
        var limits = Stylesheets.WidthLimits(Stylesheets.Read(name));

        // Assert
        limits.ShouldNotBeEmpty();
        limits.ShouldAllSatisfy(limit => limit.ShouldMatch(@"^var\(--sk-(page|form)-width[,)]"));
    }

    [Theory]
    [InlineData(Stylesheets.Components)]
    [InlineData(Stylesheets.Admin)]
    public void Each_stylesheet_honors_dark_mode_reduced_motion_and_forced_colors(string name)
    {
        // Act
        var css = Stylesheets.Read(name);

        // Assert
        css.ShouldContain("prefers-color-scheme: dark", StringComparison.Ordinal);
        css.ShouldContain("prefers-reduced-motion", StringComparison.Ordinal);
        css.ShouldContain("forced-colors: active", StringComparison.Ordinal);
    }

    [Fact]
    public void The_admin_baseline_has_both_width_tokens_touch_targets_a_focus_ring_hidden_text_and_labelled_cells()
    {
        // Act
        var css = Stylesheets.Read(Stylesheets.Admin);

        // Assert
        css.ShouldContain("--sk-page-width:", StringComparison.Ordinal);
        css.ShouldContain("--sk-form-width:", StringComparison.Ordinal);
        css.ShouldContain("--sk-target-size: 2.75rem", StringComparison.Ordinal);
        css.ShouldContain(":focus-visible", StringComparison.Ordinal);
        css.ShouldContain(".visually-hidden", StringComparison.Ordinal);
        css.ShouldContain("attr(data-label)", StringComparison.Ordinal);
    }

    [Fact]
    public void The_component_styles_move_the_skip_link_out_of_sight_and_back_on_focus_at_the_touch_size()
    {
        // Act
        var css = Stylesheets.Read(Stylesheets.Components);

        // Assert
        var hidden = css.IndexOf("    .skip-link {", StringComparison.Ordinal);
        var focused = css.IndexOf("    .skip-link:focus {", StringComparison.Ordinal);
        hidden.ShouldBeGreaterThan(0);
        focused.ShouldBeGreaterThan(hidden);
        var rule = css[hidden..focused];
        rule.ShouldContain("transform: translateY(-200%)", StringComparison.Ordinal);
        rule.ShouldContain("min-height: var(--_sk-target)", StringComparison.Ordinal);
        rule.ShouldNotContain("display: none", StringComparison.Ordinal);
        rule.ShouldNotContain("visibility", StringComparison.Ordinal);
        css[focused..css.IndexOf('}', focused, StringComparison.Ordinal)].ShouldContain("transform: none", StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_links_a_stylesheet_for_an_app_and_no_component_writes_an_inline_style()
    {
        // Arrange
        var project = Stylesheets.ProjectDirectory();

        // Act
        var sources = Directory.GetFiles(project, "*.cs", SearchOption.TopDirectoryOnly);
        var scopedStyles = Directory.GetFiles(project, "*.razor.css", SearchOption.AllDirectories);

        // Assert
        scopedStyles.ShouldBeEmpty();
        sources.ShouldNotBeEmpty();
        sources.Where(source => File.ReadAllText(source).Contains("\"style\"", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ShouldBeEmpty();
    }
}
