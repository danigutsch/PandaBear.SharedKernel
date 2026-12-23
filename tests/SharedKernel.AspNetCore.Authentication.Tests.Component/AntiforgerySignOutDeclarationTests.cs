using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Authentication.Tests.Component;

/// <summary>Tests that the antiforgery cookie is in the privacy catalog only when the application uses the antiforgery-protected sign-out.</summary>
public sealed class AntiforgerySignOutDeclarationTests
{
    [Fact]
    public void An_application_with_the_protected_sign_out_declares_the_antiforgery_cookie_as_strictly_necessary_and_registers_antiforgery()
    {
        // Arrange
        var services = new ServiceCollection().AddLogging().AddAntiforgeryProtectedSignOut();

        // Act
        using var provider = services.BuildServiceProvider();
        var catalog = provider.GetRequiredService<PrivacyCatalog>();

        // Assert
        var cookie = catalog.FindCookie(".AspNetCore.Antiforgery.AbCdEf").ShouldNotBeNull();
        cookie.Category.ShouldBe(ConsentCategory.StrictlyNecessary);
        cookie.FirstParty.ShouldBeTrue();
        cookie.IsPrefix.ShouldBeTrue();
        cookie.Lifetime.ShouldBeNull();
        catalog.RequiresConsent.ShouldBeFalse();
        provider.GetService<IAntiforgery>().ShouldNotBeNull();
    }

    [Fact]
    public void An_application_without_it_declares_nothing()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        using var provider = services.BuildServiceProvider();

        // Assert
        provider.GetServices<ProcessingDeclaration>().ShouldBeEmpty();
    }

    [Fact]
    public void Calling_it_twice_declares_the_cookie_once()
    {
        // Arrange
        var services = new ServiceCollection().AddLogging().AddAntiforgeryProtectedSignOut().AddAntiforgeryProtectedSignOut();

        // Act
        using var provider = services.BuildServiceProvider();

        // Assert
        provider.GetServices<ProcessingDeclaration>().ShouldHaveSingleItem();
    }

    [Fact]
    public void A_null_service_collection_is_refused()
    {
        // Act
        var add = () => AntiforgerySignOutServiceCollectionExtensions.AddAntiforgeryProtectedSignOut(null!);

        // Assert
        add.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("services");
    }
}
