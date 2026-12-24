using System.Net;
using static SharedKernel.AspNetCore.Localization.Tests.Component.LocalizationTestCultures;

namespace SharedKernel.AspNetCore.Localization.Tests.Component;

/// <summary>Tests that the culture cookie is set by an explicit language switch of the site itself, which leads to a page of the site.</summary>
public sealed class CultureChoiceTests
{
    [Theory]
    [InlineData("/gallery", "/pt/gallery")]
    [InlineData("/en/gallery", "/pt/gallery")]
    [InlineData("/en/gallery?page=2&q=a%2Fb", "/pt/gallery?page=2&q=a%2Fb")]
    [InlineData("/caf%C3%A9%2Fbar", "/pt/caf%C3%A9%2Fbar")]
    [InlineData("/", "/pt/")]
    [InlineData("/en", "/pt/")]
    [InlineData("/en/", "/pt/")]
    [InlineData("/en?page=2", "/pt/?page=2")]
    [InlineData("/english", "/pt/english")]
    public async Task Choosing_a_language_leads_to_the_same_page_in_it(string page, string expected)
    {
        // Arrange
        await using var site = await CultureChoiceTestApp.Start();

        // Act
        using var answer = await site.Post(CultureChoice.Address(Pt, page));

        // Assert
        answer.ShouldLeadTo(expected);
        answer.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
    }

    [Fact]
    public async Task Choosing_a_language_remembers_it_in_the_declared_cookie_for_the_browser_session()
    {
        // Arrange
        await using var site = await CultureChoiceTestApp.Start();

        // Act
        using var answer = await site.Post(CultureChoice.Address(En, "/pt/"));

        // Assert
        answer.Headers.GetValues("Set-Cookie").ShouldHaveSingleItem().ShouldBe("culture-choice=en; path=/; secure; samesite=lax; httponly");
        site.Catalog.FindCookie("culture-choice").ShouldNotBeNull().Lifetime.ShouldBeNull();
    }

    [Theory]
    [InlineData("cross-site", null)]
    [InlineData("same-site", null)]
    [InlineData(null, "https://other.example")]
    public async Task A_choice_that_another_site_posts_is_refused_and_remembers_nothing(string? fetchSite, string? origin)
    {
        // Arrange
        await using var site = await CultureChoiceTestApp.Start();

        // Act
        using var answer = await site.Post(CultureChoice.Address(En, "/"), fetchSite, origin);

        // Assert
        answer.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        answer.ShouldRememberNothing();
    }

    [Theory]
    [InlineData("/language/fr?page=%2F")]
    [InlineData("/language/EN?page=%2F")]
    public async Task A_culture_the_site_does_not_have_is_not_found_and_remembers_nothing(string address)
    {
        // Arrange
        await using var site = await CultureChoiceTestApp.Start();

        // Act
        using var answer = await site.Post(address);

        // Assert
        answer.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        answer.ShouldRememberNothing();
    }

    [Theory]
    [InlineData("")]
    [InlineData("?page=")]
    [InlineData("?page=gallery")]
    [InlineData("?page=https%3A%2F%2Fother.example%2F")]
    [InlineData("?page=%2F%2Fother.example%2F")]
    [InlineData("?page=%2F%5Cother.example")]
    [InlineData("?page=%2Fgallery%0D%0AX-Injected%3A1")]
    [InlineData("?page=%2F%C3%A9")]
    public async Task A_page_that_is_not_a_local_address_leads_to_the_home_page(string query)
    {
        // Arrange
        await using var site = await CultureChoiceTestApp.Start();

        // Act
        using var answer = await site.Post("/language/pt" + query);

        // Assert
        answer.ShouldLeadTo("/pt/");
    }

    [Fact]
    public async Task A_page_that_hides_another_host_behind_the_culture_stays_on_the_site()
    {
        // Arrange
        await using var site = await CultureChoiceTestApp.Start();

        // Act
        using var answer = await site.Post(CultureChoice.Address(Pt, "/en//other.example/"));

        // Assert
        answer.ShouldLeadTo("/pt//other.example/");
    }

    [Fact]
    public async Task A_site_under_a_path_base_stays_below_it()
    {
        // Arrange
        await using var site = await CultureChoiceTestApp.Start("/app");

        // Act
        using var answer = await site.Post("/app" + CultureChoice.Address(Pt, "/en/gallery"));

        // Assert
        answer.ShouldLeadTo("/app/pt/gallery");
        answer.Headers.GetValues("Set-Cookie").ShouldHaveSingleItem().ShouldContain("path=/app;", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Visiting_the_address_remembers_nothing()
    {
        // Arrange
        await using var site = await CultureChoiceTestApp.Start();

        // Act
        using var answer = await site.Get(CultureChoice.Address(En, "/"));

        // Assert
        answer.StatusCode.ShouldBe(HttpStatusCode.MethodNotAllowed);
        answer.ShouldRememberNothing();
    }

    [Theory]
    [InlineData("gallery")]
    [InlineData("//other.example/")]
    [InlineData("https://other.example/")]
    public void An_address_is_made_only_for_a_local_page(string page)
    {
        // Act
        var make = () => CultureChoice.Address(Pt, page);

        // Assert
        make.ShouldThrow<ArgumentException>().ParamName.ShouldBe("page");
    }

    [Theory]
    [InlineData("language")]
    [InlineData("/language/")]
    [InlineData("/{culture}")]
    [InlineData("/")]
    public void A_prefix_that_is_not_a_plain_path_is_refused(string prefix)
    {
        // Act
        var make = () => CultureChoice.Address(Pt, "/", prefix);

        // Assert
        make.ShouldThrow<ArgumentException>().ParamName.ShouldBe("prefix");
    }
}
