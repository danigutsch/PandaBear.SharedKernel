using SharedKernel.Privacy;

namespace SharedKernel.Testing.Web.Tests.Unit;

/// <summary>Tests that the rendered catalog is stable text that changes with every declaration.</summary>
public sealed class PrivacyCatalogSnapshotTests
{
    [Fact]
    public void The_rendering_lists_every_declaration_in_a_fixed_layout()
    {
        // Act
        var text = PrivacyCatalogSnapshot.Render(TestCatalogs.Site);

        // Assert
        text.ShouldBe(
            $"version: {TestCatalogs.Site.Version}\n"
            + "requires consent: Functional\n"
            + "\n"
            + "feature: Analytics\n"
            + "  purpose: Counts page views.\n"
            + "  category: Analytics\n"
            + "  requires consent: no\n"
            + "  retention: 365.00:00:00\n"
            + "  storage keys: none\n"
            + "  data: language, page path\n"
            + "  processor: Umami | EU | self-hosted | https://example.com/privacy\n"
            + "\n"
            + "feature: Session\n"
            + "  purpose: Keeps the visitor signed in.\n"
            + "  category: StrictlyNecessary\n"
            + "  requires consent: no\n"
            + "  retention: session\n"
            + "  storage keys: none\n"
            + "  data: none\n"
            + "  processor: none\n"
            + "  cookie: .AspNetCore.Cookies* | StrictlyNecessary | session | first party | The sign-in session.\n"
            + "\n"
            + "feature: Theme\n"
            + "  purpose: Remembers the theme.\n"
            + "  category: Functional\n"
            + "  requires consent: yes\n"
            + "  retention: session\n"
            + "  storage keys: none\n"
            + "  data: none\n"
            + "  processor: none\n"
            + "  cookie: theme | Functional | 30.00:00:00 | first party | The chosen theme.\n");
    }

    [Fact]
    public void The_rendering_does_not_depend_on_the_registration_order()
    {
        // Arrange
        var reversed = new PrivacyCatalog(TestCatalogs.Site.Declarations.Reverse());

        // Act
        var text = PrivacyCatalogSnapshot.Render(reversed);

        // Assert
        text.ShouldBe(PrivacyCatalogSnapshot.Render(TestCatalogs.Site));
    }

    [Fact]
    public void The_rendering_changes_when_a_declaration_changes()
    {
        // Arrange
        var changed = new PrivacyCatalog(
        [
            .. TestCatalogs.Site.Declarations.Where(static declaration => declaration.Feature != "Theme"),
            new ProcessingDeclaration(
                "Theme",
                "Remembers the theme.",
                ConsentCategory.Functional,
                [new CookieDeclaration("theme", "The chosen theme.", ConsentCategory.Functional, TimeSpan.FromDays(31), firstParty: false)],
                browserStorageKeys: ["theme-key"]),
        ]);

        // Act
        var text = PrivacyCatalogSnapshot.Render(changed);

        // Assert
        text.ShouldNotBe(PrivacyCatalogSnapshot.Render(TestCatalogs.Site));
        text.ShouldContain("storage keys: theme-key", StringComparison.Ordinal);
        text.ShouldContain("theme | Functional | 31.00:00:00 | third party |", StringComparison.Ordinal);
    }

    [Fact]
    public void A_processor_without_a_notice_link_is_rendered_as_such()
    {
        // Arrange
        var catalog = new PrivacyCatalog(
        [
            new ProcessingDeclaration("Ads", "Ads.", ConsentCategory.Marketing, dataFlow: new DataFlowDeclaration(processor: new ProcessorDeclaration("Cloud", "US", selfHosted: false))),
        ]);

        // Act
        var text = PrivacyCatalogSnapshot.Render(catalog);

        // Assert
        text.ShouldContain("processor: Cloud | US | third party | no notice link", StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_catalog_renders_its_version_only()
    {
        // Act
        var text = PrivacyCatalogSnapshot.Render(new PrivacyCatalog([]));

        // Assert
        text.ShouldBe($"version: {new PrivacyCatalog([]).Version}\nrequires consent: none\n");
    }

    [Fact]
    public void A_null_catalog_is_refused()
    {
        // Act
        var render = () => PrivacyCatalogSnapshot.Render(null!);

        // Assert
        render.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("catalog");
    }
}
