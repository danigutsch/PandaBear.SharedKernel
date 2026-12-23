using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Privacy.Tests.Unit;

/// <summary>Tests that features register their declarations and that the catalog lists exactly the registered ones.</summary>
public sealed class ProcessingDeclarationServiceCollectionExtensionsTests
{
    [Fact]
    public void The_catalog_lists_every_registered_declaration_and_only_those()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddProcessingDeclaration(Declarations.Feature("Alpha", Declarations.Cookie("a")));
        services.AddProcessingDeclaration(Declarations.Feature("Beta", Declarations.Cookie("b")));

        // Act
        using var provider = services.BuildServiceProvider();
        var catalog = provider.GetRequiredService<PrivacyCatalog>();

        // Assert
        catalog.Declarations.Select(static declaration => declaration.Feature).ShouldBe(["Alpha", "Beta"]);
        provider.GetRequiredService<PrivacyCatalog>().ShouldBeSameAs(catalog);
    }

    [Fact]
    public void A_feature_that_is_not_added_leaves_no_declaration_and_an_empty_catalog()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddProcessingDeclaration(Declarations.Feature("Active"));

        // Act
        using var provider = services.BuildServiceProvider();

        // Assert
        provider.GetRequiredService<PrivacyCatalog>().Covers("inactive").ShouldBeNull();
        provider.GetServices<ProcessingDeclaration>().ShouldHaveSingleItem().Feature.ShouldBe("Active");
    }

    [Fact]
    public void Registering_the_same_declaration_again_changes_nothing()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddProcessingDeclaration(Declarations.Feature("Alpha", Declarations.Cookie("a")));

        // Act
        services.AddProcessingDeclaration(Declarations.Feature("Alpha", Declarations.Cookie("a")));

        // Assert
        using var provider = services.BuildServiceProvider();
        provider.GetServices<ProcessingDeclaration>().ShouldHaveSingleItem();
    }

    [Fact]
    public void A_different_declaration_of_the_same_feature_and_purpose_is_refused()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddProcessingDeclaration(Declarations.Feature("Alpha", Declarations.Cookie("a")));

        // Act
        var add = () => services.AddProcessingDeclaration(Declarations.Feature("Alpha", Declarations.Cookie("b")));

        // Assert
        add.ShouldThrow<InvalidOperationException>().Message.ShouldContain("'Alpha'", StringComparison.Ordinal);
    }

    [Fact]
    public void Two_purposes_of_one_feature_are_both_registered()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddProcessingDeclaration(new ProcessingDeclaration("Alpha", "first", ConsentCategory.Functional));

        // Act
        services.AddProcessingDeclaration(new ProcessingDeclaration("Alpha", "second", ConsentCategory.Analytics));

        // Assert
        using var provider = services.BuildServiceProvider();
        provider.GetServices<ProcessingDeclaration>().Count().ShouldBe(2);
    }

    [Fact]
    public void A_cookie_claimed_twice_stops_the_catalog_with_both_features_named()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddProcessingDeclaration(Declarations.Feature("Alpha", Declarations.Cookie("shared")));
        services.AddProcessingDeclaration(Declarations.Feature("Beta", Declarations.Cookie("shared")));
        using var provider = services.BuildServiceProvider();

        // Act
        var resolve = () => provider.GetRequiredService<PrivacyCatalog>();

        // Assert
        var message = resolve.ShouldThrow<InvalidOperationException>().Message;
        message.ShouldContain("'Alpha'", StringComparison.Ordinal);
        message.ShouldContain("'Beta'", StringComparison.Ordinal);
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        // Act
        var nullServices = () => ProcessingDeclarationServiceCollectionExtensions.AddProcessingDeclaration(null!, Declarations.Feature("Alpha"));
        var nullDeclaration = () => new ServiceCollection().AddProcessingDeclaration(null!);

        // Assert
        nullServices.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("services");
        nullDeclaration.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("declaration");
    }
}
