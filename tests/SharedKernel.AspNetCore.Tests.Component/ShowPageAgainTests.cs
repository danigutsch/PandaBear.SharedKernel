using System.Net;
using Microsoft.AspNetCore.Builder;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>
/// Tests that a stale form post to a statically rendered page is answered with a redirect back to the page, and that every other
/// answer stays as it is.
/// </summary>
public sealed class ShowPageAgainTests
{
    [Theory]
    [InlineData("/orders")]
    [InlineData("/orders?draft=1&note=a%20b")]
    public async Task A_form_post_with_a_bad_antiforgery_token_is_redirected_to_the_same_page(string address)
    {
        // Arrange
        await using var host = await ShowPageAgainTestHost.Start();

        // Act
        using var response = await host.PostForm(address, StaleFormPage.FormName, "expired");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.SeeOther);
        response.Headers.Location.ShouldNotBeNull().OriginalString.ShouldBe(address);
    }

    [Fact]
    public async Task A_post_of_a_form_that_is_no_longer_on_the_page_is_redirected_to_the_page()
    {
        // Arrange
        await using var host = await ShowPageAgainTestHost.Start();
        var token = await host.CurrentToken();

        // Act
        using var response = await host.PostForm("/orders", "removed", token);

        // Assert
        token.ShouldNotBeEmpty();
        response.StatusCode.ShouldBe(HttpStatusCode.SeeOther);
        response.Headers.Location.ShouldNotBeNull().OriginalString.ShouldBe("/orders");
    }

    [Fact]
    public async Task A_current_form_post_is_handled_by_the_page()
    {
        // Arrange
        await using var host = await ShowPageAgainTestHost.Start();
        var token = await host.CurrentToken();

        // Act
        using var response = await host.PostForm("/orders", StaleFormPage.FormName, token);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldContain("saved", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_bad_request_answer_of_an_API_endpoint_is_unchanged()
    {
        // Arrange
        await using var host = await ShowPageAgainTestHost.Start();

        // Act
        using var response = await host.PostForm("/api/orders", StaleFormPage.FormName, "expired");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Headers.Location.ShouldBeNull();
    }

    [Theory]
    [InlineData("//evil.example/orders")]
    [InlineData("//evil.example/orders?draft=1")]
    public async Task A_path_that_a_browser_reads_as_another_host_is_never_a_redirect_target(string pathAndQuery)
    {
        // Arrange
        await using var host = await ShowPageAgainTestHost.Start();
        var address = host.Client.BaseAddress.ShouldNotBeNull().GetLeftPart(UriPartial.Authority) + pathAndQuery;

        // Act
        using var response = await host.PostForm(address, StaleFormPage.FormName, "expired");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Headers.Location.ShouldBeNull();
    }

    [Fact]
    public async Task The_explanation_that_the_framework_writes_in_development_is_kept()
    {
        // Arrange
        await using var host = await ShowPageAgainTestHost.Start("Development");

        // Act
        using var response = await host.PostForm("/orders", StaleFormPage.FormName, "expired");
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Headers.Location.ShouldBeNull();
        body.ShouldContain("antiforgery", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_missing_application_builder_is_rejected()
    {
        // Act
        var use = () => ((IApplicationBuilder)null!).UseShowPageAgain();

        // Assert
        use.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public async Task A_multipart_form_post_with_a_bad_antiforgery_token_is_redirected_to_the_same_page()
    {
        // Arrange
        await using var host = await ShowPageAgainTestHost.Start();

        // Act
        using var response = await host.Send(HttpMethod.Post, "/orders", static request => request.Content = new MultipartFormDataContent
        {
            { new StringContent(StaleFormPage.FormName), "_handler" },
            { new StringContent("expired"), "__RequestVerificationToken" },
        });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.SeeOther);
        response.Headers.Location.ShouldNotBeNull().OriginalString.ShouldBe("/orders");
    }

    [Fact]
    public async Task A_post_without_a_form_body_keeps_its_answer()
    {
        // Arrange
        await using var host = await ShowPageAgainTestHost.Start();

        // Act
        using var response = await host.Send(HttpMethod.Post, "/orders", static request => request.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json"));

        // Assert
        response.StatusCode.ShouldNotBe(HttpStatusCode.SeeOther);
        response.Headers.Location.ShouldBeNull();
    }
}
