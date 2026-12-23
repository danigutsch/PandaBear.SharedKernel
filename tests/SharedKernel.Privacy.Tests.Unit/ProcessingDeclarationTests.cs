namespace SharedKernel.Privacy.Tests.Unit;

/// <summary>Tests the validation of a processing declaration and when it requires consent.</summary>
public sealed class ProcessingDeclarationTests
{
    [Theory]
    [InlineData(ConsentCategory.Functional)]
    [InlineData(ConsentCategory.Analytics)]
    [InlineData(ConsentCategory.Marketing)]
    public void Every_category_except_strictly_necessary_requires_consent_by_default(ConsentCategory category)
    {
        // Act
        var declaration = new ProcessingDeclaration("Feature", "purpose", category);

        // Assert
        declaration.RequiresConsent.ShouldBeTrue();
    }

    [Fact]
    public void A_strictly_necessary_declaration_requires_no_consent()
    {
        // Act
        var declaration = new ProcessingDeclaration("Feature", "purpose", ConsentCategory.StrictlyNecessary);

        // Assert
        declaration.RequiresConsent.ShouldBeFalse();
    }

    [Fact]
    public void A_strictly_necessary_declaration_cannot_demand_consent()
    {
        // Act
        var create = () => new ProcessingDeclaration("Feature", "purpose", ConsentCategory.StrictlyNecessary, requiresConsent: true);

        // Assert
        create.ShouldThrow<ArgumentException>().ParamName.ShouldBe("requiresConsent");
    }

    [Fact]
    public void A_cookieless_declaration_with_a_self_hosted_processor_may_need_no_consent()
    {
        // Act
        var declaration = Declarations.CookielessAnalytics(requiresConsent: false);

        // Assert
        declaration.RequiresConsent.ShouldBeFalse();
    }

    [Fact]
    public void A_declaration_that_sets_a_cookie_cannot_opt_out_of_consent()
    {
        // Act
        var create = () => new ProcessingDeclaration(
            "Analytics",
            "purpose",
            ConsentCategory.Analytics,
            cookies: [Declarations.Cookie("c", ConsentCategory.Analytics)],
            dataFlow: new DataFlowDeclaration(processor: new ProcessorDeclaration("Umami", "EU", selfHosted: true)),
            requiresConsent: false);

        // Assert
        create.ShouldThrow<ArgumentException>().ParamName.ShouldBe("requiresConsent");
    }

    [Fact]
    public void A_declaration_that_uses_browser_storage_cannot_opt_out_of_consent()
    {
        // Act
        var create = () => new ProcessingDeclaration(
            "Analytics",
            "purpose",
            ConsentCategory.Analytics,
            browserStorageKeys: ["visitor"],
            dataFlow: new DataFlowDeclaration(processor: new ProcessorDeclaration("Umami", "EU", selfHosted: true)),
            requiresConsent: false);

        // Assert
        create.ShouldThrow<ArgumentException>().ParamName.ShouldBe("requiresConsent");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_declaration_without_a_self_hosted_processor_cannot_opt_out_of_consent(bool hasProcessor)
    {
        // Arrange
        var processor = hasProcessor ? new ProcessorDeclaration("Cloud analytics", "US", selfHosted: false) : null;

        // Act
        var create = () => new ProcessingDeclaration("Analytics", "purpose", ConsentCategory.Analytics, dataFlow: new DataFlowDeclaration(processor: processor), requiresConsent: false);

        // Assert
        create.ShouldThrow<ArgumentException>().ParamName.ShouldBe("requiresConsent");
    }

    [Fact]
    public void An_explicit_consent_requirement_is_kept_for_a_declaration_that_could_opt_out()
    {
        // Act
        var declaration = Declarations.CookielessAnalytics(requiresConsent: true);

        // Assert
        declaration.RequiresConsent.ShouldBeTrue();
    }

    [Theory]
    [InlineData("", "purpose")]
    [InlineData("Feature", " ")]
    public void A_blank_feature_or_purpose_is_refused(string feature, string purpose)
    {
        // Act
        var create = () => new ProcessingDeclaration(feature, purpose, ConsentCategory.Functional);

        // Assert
        create.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void A_category_that_is_not_defined_is_refused()
    {
        // Act
        var create = () => new ProcessingDeclaration("Feature", "purpose", (ConsentCategory)42);

        // Assert
        create.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("category");
    }

    [Fact]
    public void A_retention_that_is_not_positive_is_refused()
    {
        // Act
        var create = () => new DataFlowDeclaration(retention: TimeSpan.FromDays(-1));

        // Assert
        create.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("retention");
    }

    [Fact]
    public void The_same_cookie_twice_in_one_declaration_is_refused_by_name()
    {
        // Act
        var create = () => Declarations.Feature("Feature", Declarations.Cookie("theme"), Declarations.Cookie("theme"));

        // Assert
        var exception = create.ShouldThrow<ArgumentException>();
        exception.ParamName.ShouldBe("cookies");
        exception.Message.ShouldContain("'theme'", StringComparison.Ordinal);
    }

    [Fact]
    public void A_null_cookie_is_refused()
    {
        // Act
        var create = () => new ProcessingDeclaration("Feature", "purpose", ConsentCategory.Functional, cookies: [null!]);

        // Assert
        create.ShouldThrow<ArgumentException>().ParamName.ShouldBe("cookies");
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("")]
    public void A_blank_storage_key_or_data_category_is_refused(string blank)
    {
        // Act
        var keys = () => new ProcessingDeclaration("Feature", "purpose", ConsentCategory.Functional, browserStorageKeys: [blank]);
        var data = () => new DataFlowDeclaration(dataCategories: [blank]);

        // Assert
        keys.ShouldThrow<ArgumentException>().ParamName.ShouldBe("browserStorageKeys");
        data.ShouldThrow<ArgumentException>().ParamName.ShouldBe("dataCategories");
    }

    [Fact]
    public void A_declaration_keeps_a_copy_of_what_it_was_given()
    {
        // Arrange
        var cookies = new List<CookieDeclaration> { Declarations.Cookie("theme") };

        // Act
        var declaration = new ProcessingDeclaration("Feature", "purpose", ConsentCategory.Functional, cookies);
        cookies.Add(Declarations.Cookie("other"));

        // Assert
        declaration.Cookies.ShouldHaveSingleItem().Name.ShouldBe("theme");
        declaration.BrowserStorageKeys.ShouldBeEmpty();
        declaration.DataCategories.ShouldBeEmpty();
    }
}
