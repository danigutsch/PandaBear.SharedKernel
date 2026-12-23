using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Localization.Tests.Component;

/// <summary>Tests that the remembered-choice cookie is in the privacy catalog only when the site declares that it uses it.</summary>
public sealed class CultureChoiceDeclarationTests
{
    [Fact]
    public void A_site_that_remembers_the_culture_declares_a_strictly_necessary_first_party_session_cookie_that_needs_no_consent()
    {
        // Arrange
        var services = new ServiceCollection().AddCultureChoiceCookie();

        // Act
        using var provider = services.BuildServiceProvider();
        var catalog = provider.GetRequiredService<PrivacyCatalog>();

        // Assert
        var declaration = catalog.Covers(CulturePathRedirectExtensions.DefaultCookieName).ShouldNotBeNull();
        declaration.Feature.ShouldBe("Localization");
        declaration.Category.ShouldBe(ConsentCategory.StrictlyNecessary);
        declaration.RequiresConsent.ShouldBeFalse();
        declaration.Processor.ShouldBeNull();
        var cookie = catalog.FindCookie(CulturePathRedirectExtensions.DefaultCookieName).ShouldNotBeNull();
        cookie.Category.ShouldBe(ConsentCategory.StrictlyNecessary);
        cookie.FirstParty.ShouldBeTrue();
        cookie.Lifetime.ShouldBeNull();
        catalog.CategoriesRequiringConsent.ShouldBeEmpty();
    }

    [Fact]
    public void A_site_without_the_language_switch_declares_nothing()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        using var provider = services.BuildServiceProvider();

        // Assert
        provider.GetServices<ProcessingDeclaration>().ShouldBeEmpty();
        provider.GetService<PrivacyCatalog>().ShouldBeNull();
    }

    [Fact]
    public void A_cookie_name_other_than_the_default_is_the_one_declared()
    {
        // Arrange
        var services = new ServiceCollection().AddCultureChoiceCookie("language");

        // Act
        using var provider = services.BuildServiceProvider();
        var catalog = provider.GetRequiredService<PrivacyCatalog>();

        // Assert
        catalog.Covers("language").ShouldNotBeNull();
        catalog.Covers(CulturePathRedirectExtensions.DefaultCookieName).ShouldBeNull();
    }

    [Fact]
    public void Calling_it_twice_declares_the_cookie_once()
    {
        // Arrange
        var services = new ServiceCollection().AddCultureChoiceCookie().AddCultureChoiceCookie();

        // Act
        using var provider = services.BuildServiceProvider();

        // Assert
        provider.GetServices<ProcessingDeclaration>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Invalid_arguments_are_refused()
    {
        // Act
        var nullServices = () => CultureChoiceServiceCollectionExtensions.AddCultureChoiceCookie(null!);
        var blankName = () => new ServiceCollection().AddCultureChoiceCookie(" ");

        // Assert
        nullServices.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("services");
        blankName.ShouldThrow<ArgumentException>().ParamName.ShouldBe("cookieName");
    }
}
