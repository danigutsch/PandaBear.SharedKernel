using System.Net;

namespace SharedKernel.Testing.Web.Tests.Unit;

/// <summary>Tests that a response with undeclared cookies fails the assertion without leaking a value.</summary>
public sealed class PrivacyAssertionsTests
{
    [Fact]
    public void A_response_without_cookies_passes()
    {
        // Arrange
        using var response = new HttpResponseMessage(HttpStatusCode.OK);

        // Act, Assert
        PrivacyAssertions.AllCookiesDeclared(response, TestCatalogs.Site);
    }

    [Fact]
    public void Cookies_that_the_catalog_covers_pass_including_a_prefix_family_and_an_escaped_name()
    {
        // Arrange
        using var response = new HttpResponseMessage(HttpStatusCode.OK);
        response.Headers.Add("Set-Cookie", "theme=dark; path=/; samesite=lax");
        response.Headers.Add("Set-Cookie", ".AspNetCore.CookiesC1=chunk; path=/");

        // Act, Assert
        PrivacyAssertions.AllCookiesDeclared(response, TestCatalogs.Site);
    }

    [Fact]
    public void An_undeclared_cookie_fails_and_the_message_names_it_without_its_value()
    {
        // Arrange
        using var response = new HttpResponseMessage(HttpStatusCode.OK);
        response.Headers.Add("Set-Cookie", "theme=dark");
        response.Headers.Add("Set-Cookie", "tracker=visitor-secret; path=/");
        response.Headers.Add("Set-Cookie", "tracker=again");
        response.Headers.Add("Set-Cookie", "ads=visitor-secret-2");

        // Act
        var assert = () => PrivacyAssertions.AllCookiesDeclared(response, TestCatalogs.Site);

        // Assert
        var message = assert.ShouldThrow<InvalidOperationException>().Message;
        message.ShouldContain("'ads', 'tracker'", StringComparison.Ordinal);
        message.ShouldNotContain("secret", StringComparison.Ordinal);
        message.ShouldNotContain("theme", StringComparison.Ordinal);
    }

    [Fact]
    public void A_cookie_header_without_a_name_is_ignored()
    {
        // Arrange
        using var response = new HttpResponseMessage(HttpStatusCode.OK);
        response.Headers.TryAddWithoutValidation("Set-Cookie", "=orphan");
        response.Headers.TryAddWithoutValidation("Set-Cookie", "theme");

        // Act, Assert
        PrivacyAssertions.AllCookiesDeclared(response, TestCatalogs.Site);
    }

    [Fact]
    public void A_percent_encoded_cookie_name_is_compared_decoded()
    {
        // Arrange
        using var response = new HttpResponseMessage(HttpStatusCode.OK);
        response.Headers.Add("Set-Cookie", "%2EAspNetCore.Cookies=x");

        // Act, Assert
        PrivacyAssertions.AllCookiesDeclared(response, TestCatalogs.Site);
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        // Arrange
        using var response = new HttpResponseMessage(HttpStatusCode.OK);

        // Act
        var nullResponse = () => PrivacyAssertions.AllCookiesDeclared(null!, TestCatalogs.Site);
        var nullCatalog = () => PrivacyAssertions.AllCookiesDeclared(response, null!);

        // Assert
        nullResponse.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("response");
        nullCatalog.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("catalog");
    }
}
