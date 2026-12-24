using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Tests what the declarations that the packages register have in common: their version, their texts and their recipients.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class BuiltInDeclarationTests : BunitContext
{
    [Theory]
    [InlineData("en")]
    [InlineData("pt-BR")]
    public void The_catalog_version_of_the_built_in_declarations_is_pinned_and_does_not_depend_on_the_language(string culture)
    {
        // Arrange
        using var ui = new UiCulture(culture);
        using var site = ConsentSite.WithEveryBuiltInFeature();

        // Act
        var version = site.Catalog.Version;

        // Assert
        version.ShouldBe("fd878589b83d154f", userMessage: "another version makes every stored consent stale, so visitors are asked again");
    }

    [Fact]
    public void Every_declared_purpose_data_category_and_region_has_a_text_in_each_shipped_language()
    {
        // Arrange
        using var site = ConsentSite.WithEveryBuiltInFeature();

        // Act
        var untranslated = DeclaredTexts.Of(site.Catalog).Where(static text => DeclaredTexts.Portuguese.DeclaredText(text) == text).ToArray();

        // Assert
        untranslated.ShouldBeEmpty("a declared text needs a Declaration.* entry with the same English words in ConsentTexts.resx and its translation in ConsentTexts.pt-BR.resx");
    }

    [Fact]
    public void Every_shipped_declaration_text_belongs_to_a_built_in_declaration()
    {
        // Arrange
        using var site = ConsentSite.WithEveryBuiltInFeature();
        var english = ConsentTexts.For(new CultureInfo("en"));

        // Act
        var shipped = ConsentTexts.Keys.Where(static key => key.StartsWith("Declaration.", StringComparison.Ordinal)).Select(english.Get);

        // Assert
        shipped.ShouldBeEquivalentTo(DeclaredTexts.Of(site.Catalog));
    }

    [Fact]
    public void The_policy_table_shows_every_built_in_text_in_brazilian_portuguese_when_that_is_the_UI_culture()
    {
        // Arrange
        using var ui = new UiCulture("pt-BR");
        using var site = ConsentSite.WithEveryBuiltInFeature();
        site.Install(this);

        // Act
        var cut = Render<CookiePolicyTable>();

        // Assert
        cut.Find(".consent-policy").TextContent.ShouldShowInPortuguese(DeclaredTexts.OfTable(site.Catalog));
    }

    [Fact]
    public void The_privacy_notice_shows_every_built_in_text_in_brazilian_portuguese_when_that_is_the_UI_culture()
    {
        // Arrange
        using var ui = new UiCulture("pt-BR");
        using var site = ConsentSite.WithEveryBuiltInFeature();
        site.Install(this);
        Services.AddSingleton(Profiles.Large());

        // Act
        var cut = Render<PrivacyNotice>(parameters => parameters.Add(component => component.PreferencesHref, "/"));

        // Assert
        cut.Find(".privacy-notice").TextContent.ShouldShowInPortuguese(DeclaredTexts.OfProcessing(site.Catalog));
        cut.Find(NoticeMarkup.Section("transfers")).TextContent.ShouldContain("Estados Unidos", StringComparison.Ordinal);
    }

    [Fact]
    public void Every_built_in_declaration_names_a_recipient_the_same_way()
    {
        // Arrange
        using var site = ConsentSite.WithEveryBuiltInFeature();
        var recipients = site.Catalog.Declarations.Select(static declaration => declaration.Processor).OfType<ProcessorDeclaration>().Where(static processor => !processor.SelfHosted).ToArray();

        // Act
        var names = recipients.GroupBy(static processor => processor.NoticeLink, static processor => processor.Recipient).Select(static names => string.Join(" | ", names.Distinct())).ToArray();

        // Assert
        recipients.ShouldAllSatisfy(static processor => processor.NoticeLink.ShouldNotBeNull("the privacy notice tells which declarations have the same recipient"));
        names.ShouldBeEquivalentTo("Google LLC", "Meta Platforms, Inc.");
    }

    [Fact]
    public void One_transfer_for_each_recipient_covers_the_built_in_declarations_and_the_pages_use_its_name()
    {
        // Arrange
        using var site = ConsentSite.WithEveryBuiltInFeature();
        site.Install(this);
        var profile = Profiles.Large();
        profile.Transfers.Clear();
        profile.Transfers.Add(new DataTransfer { Processor = "Google LLC", Safeguard = TransferSafeguard.AdequacyDecision });
        profile.Transfers.Add(new DataTransfer { Processor = "Meta Platforms, Inc.", Safeguard = TransferSafeguard.StandardContractualClauses });
        Services.AddSingleton(profile);

        // Act
        var notice = this.RenderNotice();
        var table = Render<CookiePolicyTable>();

        // Assert
        NoticeMarkup.Facts(notice, "transfers").ShouldAllSatisfy(static fact =>
            fact.ShouldEndWith(fact.StartsWith("Google LLC, ", StringComparison.Ordinal) ? ": adequacy decision" : ": standard contractual clauses", StringComparison.Ordinal));
        string[] pages = [notice.Markup, table.Markup];
        pages.ShouldAllSatisfy(static page => page.ShouldNotContain("Google Analytics (Google LLC)", StringComparison.Ordinal));
        pages.ShouldAllSatisfy(static page => page.ShouldContain("Umami (run by this site)", StringComparison.Ordinal));
    }
}
