using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Authentication.Bff.Tests.Component;

/// <summary>Tests that the session cookies are in the privacy catalog only when token management is added.</summary>
public sealed class BffSessionDeclarationTests
{
    [Fact]
    public void Token_management_declares_the_session_and_sign_in_cookies_as_strictly_necessary()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddUserTokenManagement();

        // Act
        using var provider = services.BuildServiceProvider();
        var catalog = provider.GetRequiredService<PrivacyCatalog>();

        // Assert
        catalog.Covers(".AspNetCore.Cookies").ShouldNotBeNull().Feature.ShouldBe(BffSessionDeclaration.FeatureName);
        catalog.Covers(".AspNetCore.CookiesC1").ShouldNotBeNull();
        catalog.Covers(".AspNetCore.Correlation.AbCd").ShouldNotBeNull();
        catalog.Covers(".AspNetCore.OpenIdConnect.Nonce.AbCd").ShouldNotBeNull();
        catalog.Covers("other").ShouldBeNull();
        catalog.Declarations.ShouldHaveSingleItem().Cookies.ShouldAllSatisfy(cookie =>
        {
            cookie.Category.ShouldBe(ConsentCategory.StrictlyNecessary);
            cookie.FirstParty.ShouldBeTrue();
            cookie.IsPrefix.ShouldBeTrue();
        });
        catalog.RequiresConsent.ShouldBeFalse();
    }

    [Fact]
    public void The_session_cookie_follows_the_configured_cookie_scheme()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddUserTokenManagement(options => options.CookieScheme = "Session");

        // Act
        using var provider = services.BuildServiceProvider();
        var catalog = provider.GetRequiredService<PrivacyCatalog>();

        // Assert
        catalog.Covers(".AspNetCore.Session").ShouldNotBeNull();
        catalog.Covers(".AspNetCore.Cookies").ShouldBeNull();
    }

    [Fact]
    public void A_blank_cookie_scheme_is_left_to_the_options_check_and_declares_the_default_session_cookie()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddUserTokenManagement(options => options.CookieScheme = " ");

        // Act
        using var provider = services.BuildServiceProvider();

        // Assert
        provider.GetRequiredService<PrivacyCatalog>().Covers(".AspNetCore.Cookies").ShouldNotBeNull();
    }

    [Fact]
    public void An_application_without_token_management_declares_nothing()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        using var provider = services.BuildServiceProvider();

        // Assert
        provider.GetServices<ProcessingDeclaration>().ShouldBeEmpty();
    }

    [Fact]
    public void Adding_token_management_twice_declares_the_session_once()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddUserTokenManagement();
        services.AddUserTokenManagement();

        // Act
        using var provider = services.BuildServiceProvider();

        // Assert
        provider.GetServices<ProcessingDeclaration>().ShouldHaveSingleItem();
    }
}
