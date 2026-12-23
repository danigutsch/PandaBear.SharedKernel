namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>Tests that a response marked as following the visitor's consent varies by the consent cookie and the privacy signals, and only then.</summary>
public sealed class ConsentVaryTests
{
    [Fact]
    public async Task A_response_marked_as_varying_by_consent_varies_by_the_cookie_and_both_privacy_signals()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Get("/varied");

        // Assert
        string.Join('|', response.Headers.Vary).ShouldBe("Cookie|Sec-GPC|DNT");
    }

    [Theory]
    [InlineData("Accept-Encoding", "Accept-Encoding|Cookie|Sec-GPC|DNT")]
    [InlineData("Accept-Encoding, cookie", "Accept-Encoding|cookie|Sec-GPC|DNT")]
    [InlineData("dnt,Cookie , SEC-GPC", "dnt|Cookie|SEC-GPC")]
    [InlineData("*", "*")]
    public async Task Values_the_response_already_varies_by_are_kept_and_none_is_added_twice(string existing, string expected)
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Get("/varied?vary=" + Uri.EscapeDataString(existing));

        // Assert
        string.Join('|', response.Headers.Vary).ShouldBe(expected);
    }

    [Fact]
    public async Task A_site_where_nothing_needs_consent_gets_no_vary_header()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: [TestFeatures.Session]);
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Get("/varied");

        // Assert
        response.Headers.Contains("Vary").ShouldBeFalse("every visitor gets the same content, so a shared cache may keep it");
    }

    [Fact]
    public async Task Reading_the_consent_state_alone_adds_no_vary_header()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Get("/state");

        // Assert
        response.Headers.Contains("Vary").ShouldBeFalse("a server-side sender reads the state without changing the page");
    }

    [Fact]
    public async Task A_response_that_already_started_is_left_alone_without_failing()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Get("/varied-late");
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        body.ShouldBe("late");
        response.Headers.Contains("Vary").ShouldBeFalse("the headers were already sent");
    }

    [Fact]
    public void A_missing_request_is_refused()
    {
        // Act
        var vary = () => ConsentResponseExtensions.VaryByConsent(null!);

        // Assert
        vary.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("context");
    }
}
