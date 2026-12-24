using System.Globalization;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Tests the table of declared cookies and processors.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class CookiePolicyTableTests : BunitContext
{
    private static readonly ConsentTexts English = ConsentTexts.For(new CultureInfo("en"));

    [Fact]
    public void Cookies_are_grouped_by_category_in_category_order_with_purpose_lifetime_and_provider()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Marketing, Features.Analytics, Features.Functional]);
        site.Install(this);

        // Act
        var cut = Render<CookiePolicyTable>(parameters => parameters.Add(component => component.Texts, English));

        // Assert
        cut.FindAll("h3").Select(heading => heading.TextContent).ShouldBeEquivalentTo("Strictly necessary", "Preferences", "Analytics", "Marketing");
        var analytics = cut.Find("section[aria-labelledby=consent-policy-analytics]");
        analytics.QuerySelectorAll("table")[0].QuerySelector("caption")!.TextContent.ShouldBe("Cookies: Analytics");
        var row = analytics.QuerySelectorAll("table")[0].QuerySelectorAll("tbody tr").ShouldHaveSingleItem();
        row.Children.Select(cell => cell.TextContent).ShouldBeEquivalentTo("_stats", "Tells visits apart.", "30 days", "Stats Inc.");
        var marketing = cut.Find("section[aria-labelledby=consent-policy-marketing] tbody tr");
        marketing.Children.Select(cell => cell.TextContent).ShouldBeEquivalentTo("_ads", "Remembers advertisements.", "45 minutes", "Third party");
        var functional = cut.Find("section[aria-labelledby=consent-policy-functional] tbody tr");
        functional.Children.Select(cell => cell.TextContent).ShouldBeEquivalentTo("theme", "Colour scheme.", "Session", "This site");
    }

    [Fact]
    public void Processors_are_listed_under_their_category_with_region_purpose_data_retention_and_notice()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<CookiePolicyTable>(parameters => parameters.Add(component => component.Texts, English));

        // Assert
        var table = cut.Find("section[aria-labelledby=consent-policy-analytics]").QuerySelectorAll("table")[1];
        table.QuerySelector("caption")!.TextContent.ShouldBe("Processors: Analytics");
        var row = table.QuerySelectorAll("tbody tr").ShouldHaveSingleItem();
        row.Children.Select(cell => cell.TextContent).ShouldBeEquivalentTo("Stats Inc.Privacy notice", "Brazil", "Counts visits.", "page path, browser", "2 hours");
        row.QuerySelector("a")!.GetAttribute("href").ShouldBe("https://stats.example/privacy");
        row.QuerySelector("a")!.GetAttribute("rel").ShouldBe("noopener noreferrer");
    }

    [Fact]
    public void A_self_hosted_processor_without_retention_or_link_says_so()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.SelfHostedCounter]);
        site.Install(this);

        // Act
        var cut = Render<CookiePolicyTable>(parameters => parameters.Add(component => component.Texts, English));

        // Assert
        var row = cut.Find("section[aria-labelledby=consent-policy-analytics] tbody tr");
        row.Children.Select(cell => cell.TextContent).ShouldBeEquivalentTo("Our server (run by this site)", "Brazil", "Counts pages.", string.Empty, "Not stated");
        row.QuerySelector("a").ShouldBeNull("the processor declared no privacy notice");
    }

    [Theory]
    [InlineData(1, "1 minute")]
    [InlineData(59, "59 minutes")]
    [InlineData(60, "1 hour")]
    [InlineData(180, "3 hours")]
    [InlineData(1440, "1 day")]
    [InlineData(1440 * 30, "30 days")]
    public void A_lifetime_is_written_in_the_largest_whole_unit(int minutes, string expected)
    {
        // Act
        var written = English.Lifetime(TimeSpan.FromMinutes(minutes));

        // Assert
        written.ShouldBe(expected);
    }

    [Theory]
    [InlineData("en", 1, "1 month")]
    [InlineData("en", 13, "13 months")]
    [InlineData("en", 12, "1 year")]
    [InlineData("en", 60, "5 years")]
    [InlineData("pt-BR", 1, "1 mês")]
    [InlineData("pt-BR", 13, "13 meses")]
    [InlineData("pt-BR", 12, "1 ano")]
    [InlineData("pt-BR", 60, "5 anos")]
    public void A_retention_in_calendar_months_is_shown_in_months_or_whole_years(string culture, int months, string expected)
    {
        // Arrange
        using var site = ConsentSite.Create([Features.SelfHostedCounterKept(RetentionPeriod.FromMonths(months))]);
        site.Install(this);

        // Act
        var cut = Render<CookiePolicyTable>(parameters => parameters.Add(component => component.Texts, ConsentTexts.For(new CultureInfo(culture))));

        // Assert
        cut.Find("section[aria-labelledby=consent-policy-analytics] tbody tr").Children[4].TextContent.ShouldBe(expected);
    }

    [Fact]
    public void A_lifetime_below_a_minute_is_written_as_one_minute()
    {
        // Act
        var written = English.Lifetime(TimeSpan.FromSeconds(5));

        // Assert
        written.ShouldBe("1 minute");
    }

    [Fact]
    public void Tables_are_accessible_with_captions_column_headers_row_headers_and_a_focusable_scroll_region()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<CookiePolicyTable>(parameters => parameters.Add(component => component.Texts, English));

        // Assert
        cut.FindAll("thead th").ShouldAllSatisfy(header => header.GetAttribute("scope").ShouldBe("col"));
        cut.FindAll("tbody th").ShouldAllSatisfy(header => header.GetAttribute("scope").ShouldBe("row"));
        var regions = cut.FindAll(".consent-policy__scroll");
        regions.ShouldAllSatisfy(region => region.GetAttribute("tabindex").ShouldBe("0", "a scrolling region must be reachable by keyboard"));
        regions.ShouldAllSatisfy(region => region.GetAttribute("role").ShouldBe("region"));
        regions.ShouldAllSatisfy(region => region.GetAttribute("aria-label").ShouldNotBeNull());
    }

    [Fact]
    public void The_table_speaks_brazilian_portuguese_when_asked_to()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<CookiePolicyTable>(parameters => parameters
            .Add(component => component.Texts, ConsentTexts.For(new CultureInfo("pt-BR")))
            .Add(component => component.Class, "mine")
            .AddUnmatched("data-test", "policy"));

        // Assert
        cut.Find("section[aria-labelledby=consent-policy-analytics] h3").TextContent.ShouldBe("Análise");
        cut.Find("thead").TextContent.ShouldContain("Finalidade", StringComparison.Ordinal);
        cut.Find("section[aria-labelledby=consent-policy-analytics] tbody tr").Children[2].TextContent.ShouldBe("30 dias");
        cut.Find(".consent-policy").GetAttribute("class").ShouldBe("consent-policy mine");
        cut.Find(".consent-policy").GetAttribute("data-test").ShouldBe("policy");
    }

    [Fact]
    public void The_table_takes_its_words_from_the_current_UI_culture_when_none_are_given()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);
        using var culture = new UiCulture("pt-BR");

        // Act
        var cut = Render<CookiePolicyTable>();

        // Assert
        cut.Find("section[aria-labelledby=consent-policy-analytics] h3").TextContent.ShouldBe("Análise");
    }
}
