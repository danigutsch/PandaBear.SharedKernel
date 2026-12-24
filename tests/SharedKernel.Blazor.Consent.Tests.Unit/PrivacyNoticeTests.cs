using System.Globalization;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Tests that the privacy notice follows the operator profile and the catalog, and leaves out what does not apply.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class PrivacyNoticeTests : BunitContext
{
    private static readonly ConsentTexts English = ConsentTexts.For(new CultureInfo("en"));

    [Fact]
    public void A_small_operator_gets_only_the_sections_that_apply()
    {
        // Arrange
        using var site = this.InstallNotice(Profiles.Small(), Features.Analytics);

        // Act
        var cut = this.RenderNotice();

        // Assert
        cut.FindAll("h2").Select(heading => heading.TextContent).ShouldBe(
        [
            "Who is responsible for your data", "What we process and why", "Who receives your data", "How long we keep other data", "Your rights",
            "Withdrawing your consent", "Complaints to an authority",
        ]);
        NoticeMarkup.Facts(cut, "controller").ShouldBe(
        [
            "Name: Example Tours Ltd", "Postal address: 1 Example Street, Exampletown", "Company number: 12345", "Contact e-mail: privacy@tours.example",
        ]);
        NoticeMarkup.Facts(cut, "retention").ShouldBe(["Server logs: 30 days"]);
        cut.FindAll("h3").Select(heading => heading.TextContent).ShouldBe(["General Personal Data Protection Law (LGPD)"]);
        cut.Find(NoticeMarkup.Section("rights")).QuerySelectorAll("li").Length.ShouldBe(11);
        cut.Find(NoticeMarkup.Section("authorities") + " a").GetAttribute("href").ShouldBe("https://authority.example/complaints");
        cut.FindAll("mark").ShouldBeEmpty("every value is configured");
    }

    [Fact]
    public void A_larger_operator_gets_the_officer_the_representative_the_transfers_and_both_regimes()
    {
        // Arrange
        using var site = this.InstallNotice(Profiles.Large(), Features.Analytics);

        // Act
        var cut = this.RenderNotice();

        // Assert
        cut.FindAll("h2").Select(heading => heading.TextContent).ShouldBe(
        [
            "Who is responsible for your data", "Data protection officer", "Representative of the controller", "What we process and why",
            "Who receives your data", "Transfers to other regions", "How long we keep other data", "Your rights", "Withdrawing your consent",
            "Complaints to an authority",
        ]);
        NoticeMarkup.Facts(cut, "officer").ShouldBe(["Name: Example Officer", "Contact e-mail: officer@group.example"]);
        NoticeMarkup.Facts(cut, "representative").ShouldBe(
            ["Name: Example Representative Ltd", "Postal address: 2 Other Street, Othertown", "Contact e-mail: representative@group.example"]);
        NoticeMarkup.Facts(cut, "transfers").ShouldBe(
            ["Stats Inc., Brazil: standard contractual clauses (Where to obtain a copy)", "Southland: adequacy decision"]);
        cut.Find(NoticeMarkup.Section("transfers") + " a").GetAttribute("href").ShouldBe("https://group.example/clauses");
        NoticeMarkup.Facts(cut, "retention").ShouldBe(["Server logs: 90 days", "Booking requests: 365 days"]);
        cut.FindAll("h3").Select(heading => heading.TextContent).ShouldBe(
            ["General Data Protection Regulation (GDPR)", "General Personal Data Protection Law (LGPD)"]);
        cut.Find(NoticeMarkup.Section("rights")).QuerySelectorAll("li").Length.ShouldBe(19);
        cut.FindAll(NoticeMarkup.Section("authorities") + " li").Select(item => NoticeMarkup.Squash(item.TextContent)).ShouldBe(
            ["First Authority (Northland)", "Second Authority (Southland)"]);
    }

    [Fact]
    public void An_officer_without_a_name_is_given_by_contact_alone()
    {
        // Arrange
        var profile = Profiles.Small();
        profile.DataProtectionOfficer = new DataProtectionOfficer { Email = "officer@tours.example" };
        using var site = this.InstallNotice(profile);

        // Act
        var cut = this.RenderNotice();

        // Assert
        NoticeMarkup.Facts(cut, "officer").ShouldBe(["Contact e-mail: officer@tours.example"]);
        cut.Find(NoticeMarkup.Section("officer") + " a").GetAttribute("href").ShouldBe("mailto:officer@tours.example");
    }

    [Fact]
    public void Processing_states_purpose_consent_data_storage_recipient_and_retention_from_the_catalog()
    {
        // Arrange
        using var site = this.InstallNotice(Profiles.Small(), Features.Analytics, Features.SelfHostedCounter);

        // Act
        var cut = this.RenderNotice();

        // Assert
        var items = cut.FindAll(NoticeMarkup.Section("processing") + " .privacy-notice__item");
        var analytics = items.Where(item => item.TextContent.Contains("Counts visits.", StringComparison.Ordinal)).ShouldHaveSingleItem();
        analytics.QuerySelectorAll("li").Select(detail => detail.TextContent).ShouldBe(
        [
            "Legal basis: your consent", "Data: page path, browser", "Stored in your browser: _stats (30 days)", "Received by: Stats Inc.",
            "How long the data is kept: 2 hours",
        ]);
        var counter = items.Where(item => item.TextContent.Contains("Counts pages.", StringComparison.Ordinal)).ShouldHaveSingleItem();
        counter.QuerySelectorAll("li").Select(detail => detail.TextContent).ShouldBe(
            ["Legal basis: performance of a contract", "Received by: Our server (run by this site)", "How long the data is kept: Not stated"]);
        var token = items.Where(item => item.TextContent.Contains("Protects forms", StringComparison.Ordinal)).ShouldHaveSingleItem();
        token.QuerySelectorAll("li").Select(detail => detail.TextContent).Take(2).ShouldBe(["Legal basis: legitimate interests", "Interest pursued: Keeping the site safe"]);
        cut.FindAll(NoticeMarkup.Section("recipients") + " li").Select(item => NoticeMarkup.Squash(item.TextContent)).ShouldBe(
            ["Our server (run by this site), Brazil", "Stats Inc., Brazil (Privacy notice)"]);
    }

    [Fact]
    public void Without_a_recipient_or_consent_the_notice_says_so_and_has_no_withdrawal_section()
    {
        // Arrange
        using var site = this.InstallNotice(Profiles.Small());

        // Act
        var cut = this.RenderNotice();

        // Assert
        NoticeMarkup.Squash(cut.Find(NoticeMarkup.Section("recipients")).TextContent).ShouldContain("This site declares no recipient of your data.", StringComparison.Ordinal);
        cut.FindAll(NoticeMarkup.Section("withdrawal")).ShouldBeEmpty("there is no consent to withdraw");
    }

    [Fact]
    public void Withdrawal_links_the_preferences_and_refuses_to_render_without_their_address()
    {
        // Arrange
        using var site = this.InstallNotice(Profiles.Small(), Features.Analytics);

        // Act
        var cut = this.RenderNotice();
        var blank = () => Render<WithdrawalSection>(parameters => parameters.Add(component => component.PreferencesHref, " "));

        // Assert
        cut.Find(NoticeMarkup.Section("withdrawal") + " a").GetAttribute("href").ShouldBe("/privacy/cookies");
        blank.ShouldThrow<InvalidOperationException>().Message.ShouldContain("PreferencesHref", StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_values_show_a_marker()
    {
        // Arrange
        var profile = new OperatorProfile
        {
            Representative = new OperatorRepresentative(),
            DataProtectionOfficer = new DataProtectionOfficer(),
            Retention = { new RetentionStatement() },
            LegalBases = { new LegalBasisStatement { Feature = "Antiforgery", Basis = LegalBasis.LegitimateInterests } },
        };
        using var site = this.InstallNotice(profile, Features.Analytics);

        // Act
        var cut = this.RenderNotice();

        // Assert
        string[] marked = ["controller", "officer", "representative", "processing", "transfers", "retention", "rights", "authorities"];
        marked.ShouldAllSatisfy(section => cut.FindAll(NoticeMarkup.Section(section) + " mark").Count.ShouldBeGreaterThan(0));
        cut.FindAll(NoticeMarkup.Section("processing") + " li").Select(item => item.TextContent).ShouldContain("Interest pursued: (not configured)");
        cut.FindAll(NoticeMarkup.Section("processing") + " li").Select(item => item.TextContent).ShouldContain("Legal basis: (not configured)");
        cut.FindAll("mark").Select(mark => mark.TextContent).Distinct().ShouldBe(["(not configured)"]);
    }

    [Fact]
    public void An_authority_without_an_address_shows_its_name_and_a_marker()
    {
        // Arrange
        var profile = Profiles.Small();
        profile.SupervisoryAuthorities[0].ComplaintAddress = null;
        using var site = this.InstallNotice(profile);

        // Act
        var cut = this.RenderNotice();

        // Assert
        NoticeMarkup.Squash(cut.Find(NoticeMarkup.Section("authorities") + " li").TextContent).ShouldBe("Example Authority (not configured)");
    }

    [Theory]
    [InlineData("en")]
    [InlineData("pt-BR")]
    public void Both_languages_render_every_heading_with_the_same_structure(string culture)
    {
        // Arrange
        using var ui = new UiCulture(culture);
        using var site = this.InstallNotice(Profiles.Large(), Features.Analytics);
        var texts = ConsentTexts.For(new CultureInfo(culture));

        // Act
        var cut = Render<PrivacyNotice>(parameters => parameters.Add(component => component.PreferencesHref, "/privacy/cookies"));

        // Assert
        cut.FindAll("h2").Count.ShouldBe(10);
        cut.FindAll("section").ShouldAllSatisfy(section => cut.Find("#" + section.GetAttribute("aria-labelledby")).TagName.ShouldBe("H2"));
        cut.Find("#privacy-notice-rights").TextContent.ShouldBe(texts.Get("Notice.Rights.Title"));
        NoticeKeys.Rights(PrivacyRegime.Gdpr).ShouldAllSatisfy(key => cut.Markup.ShouldContain(texts.Get(key), StringComparison.Ordinal));
        cut.FindAll("script").ShouldBeEmpty("the notice works without JavaScript");
    }

    [Theory]
    [InlineData("en", "Company number", "Knowing what is read")]
    [InlineData("pt-BR", "Número da empresa", "Saber o que é lido")]
    public void Each_language_renders_the_operators_own_texts(string culture, string label, string interest)
    {
        // Arrange
        using var ui = new UiCulture(culture);
        var profile = Profiles.Small();
        profile.LegalBases[0].Interest = "Knowing what is read";
        var portuguese = Profiles.Small();
        portuguese.Identification[0].Label = "Número da empresa";
        portuguese.LegalBases[0].Interest = "Saber o que é lido";
        profile.Localized["pt"] = portuguese;
        using var site = this.InstallNotice(profile);

        // Act
        var cut = Render<PrivacyNotice>(parameters => parameters.Add(component => component.PreferencesHref, "/"));

        // Assert
        NoticeMarkup.Facts(cut, "controller")[2].ShouldBe($"{label}: 12345");
        cut.Find(NoticeMarkup.Section("processing")).TextContent.ShouldContain(interest, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_server_logs_the_retention_section_has_no_log_line_and_without_other_data_there_is_none()
    {
        // Arrange
        var profile = Profiles.Large();
        profile.ServerLogRetention = null;
        using var site = this.InstallNotice(profile);

        // Act
        var other = NoticeMarkup.Facts(this.RenderNotice(), "retention");
        profile.Retention.Clear();
        var empty = this.RenderNotice();

        // Assert
        other.ShouldBe(["Booking requests: 365 days"]);
        empty.FindAll(NoticeMarkup.Section("retention")).ShouldBeEmpty("nothing is configured to be kept");
    }

    [Theory]
    [InlineData("en", "6 months", "5 years", "13 months")]
    [InlineData("pt-BR", "6 meses", "5 anos", "13 meses")]
    public void Periods_in_months_and_years_are_shown_as_such(string culture, string logs, string bookings, string counts)
    {
        // Arrange
        using var ui = new UiCulture(culture);
        var profile = Profiles.Large();
        profile.ServerLogRetention = RetentionPeriod.FromMonths(6);
        profile.Retention[0].Period = RetentionPeriod.FromYears(5);
        using var site = this.InstallNotice(profile, Features.SelfHostedCounterKept(RetentionPeriod.FromMonths(13)));

        // Act
        var cut = Render<PrivacyNotice>(parameters => parameters.Add(component => component.PreferencesHref, "/"));

        // Assert
        cut.FindAll(NoticeMarkup.Section("retention") + " dd").Select(period => NoticeMarkup.Squash(period.TextContent)).ShouldBe([logs, bookings]);
        cut.Find(NoticeMarkup.Section("processing")).TextContent.ShouldContain(counts, StringComparison.Ordinal);
    }

    [Fact]
    public void Sections_can_be_placed_one_by_one_at_another_heading_level()
    {
        // Arrange
        using var site = this.InstallNotice(Profiles.Small());

        // Act
        var cut = Render<RightsSection>(parameters => parameters
            .Add(component => component.Texts, English)
            .Add(component => component.HeadingLevel, 3)
            .Add(component => component.Class, "legal")
            .AddUnmatched("lang", "en"));

        // Assert
        cut.Find("h3").TextContent.ShouldBe("Your rights");
        cut.Find("h4").TextContent.ShouldBe("General Personal Data Protection Law (LGPD)");
        cut.Find("section").GetAttribute("class").ShouldBe("privacy-notice__section legal");
        cut.Find("section").GetAttribute("lang").ShouldBe("en");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void A_heading_level_that_leaves_no_level_for_the_inner_headings_is_refused(int level)
    {
        // Arrange
        using var site = this.InstallNotice(Profiles.Small());

        // Act
        var render = () => Render<RightsSection>(parameters => parameters.Add(component => component.HeadingLevel, level));

        // Assert
        render.ShouldThrow<InvalidOperationException>().Message.ShouldContain("HeadingLevel", StringComparison.Ordinal);
    }

    [Fact]
    public void Configured_values_are_encoded()
    {
        // Arrange
        var profile = Profiles.Small();
        profile.LegalName = "<script>alert(1)</script>";
        using var site = this.InstallNotice(profile);

        // Act
        var cut = this.RenderNotice();

        // Assert
        cut.FindAll("script").ShouldBeEmpty("a setting is text, not markup");
    }

    [Fact]
    public void A_regime_without_a_list_of_rights_is_refused()
    {
        // Act
        var read = () => NoticeKeys.Rights((PrivacyRegime)99);

        // Assert
        read.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("regime");
    }
}
