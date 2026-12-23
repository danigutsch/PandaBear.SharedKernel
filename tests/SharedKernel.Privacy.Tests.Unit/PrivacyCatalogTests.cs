using SharedKernel.Testing;
using System.Globalization;

namespace SharedKernel.Privacy.Tests.Unit;

/// <summary>Tests that the catalog refuses cookie conflicts, answers lookups and versions its declarations.</summary>
public sealed class PrivacyCatalogTests
{
    [Fact]
    public void Two_features_that_claim_the_same_cookie_name_are_refused_and_named()
    {
        // Act
        var create = () => new PrivacyCatalog([Declarations.Feature("Alpha", Declarations.Cookie("theme")), Declarations.Feature("Beta", Declarations.Cookie("theme"))]);

        // Assert
        var message = create.ShouldThrow<InvalidOperationException>().Message;
        message.ShouldContain("'theme'", StringComparison.Ordinal);
        message.ShouldContain("'Alpha'", StringComparison.Ordinal);
        message.ShouldContain("'Beta'", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("auth.", true, "auth.session", false)]
    [InlineData("auth.session", false, "auth.", true)]
    [InlineData("auth.", true, "auth.x.", true)]
    [InlineData("auth.x.", true, "auth.", true)]
    public void A_cookie_name_that_falls_under_another_features_prefix_is_refused(string firstName, bool firstIsPrefix, string secondName, bool secondIsPrefix)
    {
        // Arrange
        var first = Declarations.Feature("Alpha", Declarations.Cookie(firstName, isPrefix: firstIsPrefix));
        var second = Declarations.Feature("Beta", Declarations.Cookie(secondName, isPrefix: secondIsPrefix));

        // Act
        var create = () => new PrivacyCatalog([first, second]);

        // Assert
        var message = create.ShouldThrow<InvalidOperationException>().Message;
        message.ShouldContain("'Alpha'", StringComparison.Ordinal);
        message.ShouldContain("'Beta'", StringComparison.Ordinal);
    }

    [Fact]
    public void Cookies_that_neither_match_nor_share_a_prefix_are_accepted_and_found()
    {
        // Arrange
        var catalog = new PrivacyCatalog([
            Declarations.Feature("Alpha", Declarations.Cookie("auth.", isPrefix: true)),
            Declarations.Feature("Beta", Declarations.Cookie("author"), Declarations.Cookie("theme"))]);

        // Act
        var covered = catalog.Covers("auth.7");
        var exact = catalog.Covers("theme");
        var unknown = catalog.Covers("Theme");

        // Assert
        covered.ShouldNotBeNull().Feature.ShouldBe("Alpha");
        exact.ShouldNotBeNull().Feature.ShouldBe("Beta");
        unknown.ShouldBeNull();
    }

    [Fact]
    public void A_cookie_is_found_with_its_own_category()
    {
        // Arrange
        var feature = new ProcessingDeclaration(
            "Mixed",
            "purpose",
            ConsentCategory.Functional,
            [Declarations.Cookie("session", ConsentCategory.StrictlyNecessary), Declarations.Cookie("theme", ConsentCategory.Functional)]);
        var catalog = new PrivacyCatalog([feature]);

        // Act
        var session = catalog.FindCookie("session");
        var missing = catalog.FindCookie("other");

        // Assert
        session.ShouldNotBeNull().Category.ShouldBe(ConsentCategory.StrictlyNecessary);
        missing.ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Looking_up_a_blank_cookie_name_is_refused(string name)
    {
        // Arrange
        var catalog = new PrivacyCatalog([]);

        // Act
        var cover = () => catalog.Covers(name);

        // Assert
        cover.ShouldThrow<ArgumentException>().ParamName.ShouldBe("cookieName");
    }

    [Fact]
    public void A_null_list_or_a_null_declaration_is_refused()
    {
        // Act
        var nullList = () => new PrivacyCatalog(null!);
        var nullItem = () => new PrivacyCatalog([null!]);

        // Assert
        nullList.ShouldThrow<ArgumentNullException>();
        nullItem.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public void A_catalog_where_nothing_requires_consent_needs_no_banner()
    {
        // Arrange
        var necessary = new ProcessingDeclaration("Session", "purpose", ConsentCategory.StrictlyNecessary, [Declarations.Cookie("session", ConsentCategory.StrictlyNecessary)]);

        // Act
        var catalog = new PrivacyCatalog([necessary, Declarations.CookielessAnalytics(requiresConsent: false)]);

        // Assert
        catalog.RequiresConsent.ShouldBeFalse();
        catalog.CategoriesRequiringConsent.ShouldBeEmpty();
    }

    [Fact]
    public void An_empty_catalog_needs_no_consent_and_has_a_version()
    {
        // Act
        var catalog = new PrivacyCatalog([]);

        // Assert
        catalog.RequiresConsent.ShouldBeFalse();
        catalog.Declarations.ShouldBeEmpty();
        catalog.Version.Length.ShouldBe(16);
    }

    [Fact]
    public void The_categories_that_require_consent_are_listed_once_in_ascending_order()
    {
        // Arrange
        var marketing = new ProcessingDeclaration("Ads", "purpose", ConsentCategory.Marketing);
        var functional = Declarations.Feature("Theme", Declarations.Cookie("theme"));
        var moreFunctional = Declarations.Feature("Language", Declarations.Cookie("lang"));

        // Act
        var catalog = new PrivacyCatalog([marketing, functional, moreFunctional, Declarations.CookielessAnalytics(requiresConsent: false)]);

        // Assert
        catalog.CategoriesRequiringConsent.ShouldBe([ConsentCategory.Functional, ConsentCategory.Marketing]);
        catalog.RequiresConsent.ShouldBeTrue();
    }

    [Fact]
    public void The_version_does_not_depend_on_the_order_of_the_declarations()
    {
        // Arrange
        var alpha = Declarations.Feature("Alpha", Declarations.Cookie("a"), Declarations.Cookie("b"));
        var reversedCookies = Declarations.Feature("Alpha", Declarations.Cookie("b"), Declarations.Cookie("a"));
        var beta = Declarations.Feature("Beta", Declarations.Cookie("c"));

        // Act
        var forward = new PrivacyCatalog([alpha, beta]);
        var backward = new PrivacyCatalog([beta, reversedCookies]);

        // Assert
        backward.Version.ShouldBe(forward.Version);
        backward.Declarations.Select(static declaration => declaration.Feature).ShouldBe(forward.Declarations.Select(static declaration => declaration.Feature));
    }

    [Fact]
    public void The_version_is_the_same_under_every_culture_and_has_a_fixed_value()
    {
        // Arrange
        var declaration = new ProcessingDeclaration(
            "Theme",
            "Remembers the theme.",
            ConsentCategory.Functional,
            [new CookieDeclaration("theme", "Theme.", ConsentCategory.Functional, TimeSpan.FromDays(1234567.5))]);
        var current = new PrivacyCatalog([declaration]).Version;

        // Act
        using var scope = new CultureScope(new CultureInfo("tr-TR"));
        var turkish = new PrivacyCatalog([declaration]).Version;

        // Assert
        turkish.ShouldBe(current);
        current.ShouldBe("ec3891dd5fc4141e");
    }

    [Fact]
    public void The_version_changes_when_any_part_of_a_declaration_changes()
    {
        // Arrange
        var baseline = new PrivacyCatalog([Declarations.Variant()]).Version;

        // Act
        var versions = new[]
        {
            Declarations.Variant(purpose: "other"),
            Declarations.Variant(category: ConsentCategory.Marketing),
            Declarations.Variant(cookie: "other"),
            Declarations.Variant(cookieCategory: ConsentCategory.Marketing),
            Declarations.Variant(lifetime: TimeSpan.FromDays(1)),
            Declarations.Variant(prefix: true),
            Declarations.Variant(key: "other"),
            Declarations.Variant(data: "other"),
            Declarations.Variant(declared: new ProcessorDeclaration("Other", "EU", selfHosted: true)),
            Declarations.Variant(declared: new ProcessorDeclaration("Umami", "BR", selfHosted: true)),
            Declarations.Variant(declared: new ProcessorDeclaration("Umami", "EU", selfHosted: false)),
            Declarations.Variant(declared: new ProcessorDeclaration("Umami", "EU", selfHosted: true, new Uri("https://example.com/privacy"))),
            Declarations.Variant(retention: TimeSpan.FromDays(30)),
        }.Select(static declaration => new PrivacyCatalog([declaration]).Version).ToArray();

        // Assert
        versions.ShouldAllSatisfy(version => version.ShouldNotBe(baseline));
        versions.Distinct().Count().ShouldBe(versions.Length);
    }

    [Fact]
    public void The_version_changes_when_a_declaration_is_added_and_when_consent_is_no_longer_required()
    {
        // Arrange
        var analytics = Declarations.CookielessAnalytics(requiresConsent: true);

        // Act
        var one = new PrivacyCatalog([analytics]).Version;
        var two = new PrivacyCatalog([analytics, Declarations.Feature("Theme")]).Version;
        var exempt = new PrivacyCatalog([Declarations.CookielessAnalytics(requiresConsent: false)]).Version;

        // Assert
        two.ShouldNotBe(one);
        exempt.ShouldNotBe(one);
    }

    [Fact]
    public void A_value_that_moves_between_neighbouring_fields_is_a_different_declaration()
    {
        // Arrange
        var first = new ProcessingDeclaration("ab", "c", ConsentCategory.Functional);
        var second = new ProcessingDeclaration("a", "bc", ConsentCategory.Functional);

        // Act
        var firstVersion = new PrivacyCatalog([first]).Version;
        var secondVersion = new PrivacyCatalog([second]).Version;

        // Assert
        secondVersion.ShouldNotBe(firstVersion);
    }
}
