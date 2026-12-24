namespace SharedKernel.Privacy.Tests.Unit;

/// <summary>Tests that the cookie and processor declarations refuse values that would make the catalog meaningless.</summary>
public sealed class CookieAndProcessorDeclarationTests
{
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a b")]
    [InlineData("a;b")]
    [InlineData("a=b")]
    public void A_cookie_name_that_is_blank_or_not_a_cookie_name_is_refused(string name)
    {
        // Act
        var create = () => new CookieDeclaration(name, "purpose", ConsentCategory.Functional);

        // Assert
        create.ShouldThrow<ArgumentException>().ParamName.ShouldBe("name");
    }

    [Fact]
    public void A_cookie_without_a_purpose_is_refused()
    {
        // Act
        var create = () => new CookieDeclaration("c", " ", ConsentCategory.Functional);

        // Assert
        create.ShouldThrow<ArgumentException>().ParamName.ShouldBe("purpose");
    }

    [Fact]
    public void A_cookie_category_that_is_not_defined_is_refused()
    {
        // Act
        var create = () => new CookieDeclaration("c", "purpose", (ConsentCategory)99);

        // Assert
        create.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("category");
    }

    [Fact]
    public void A_cookie_lifetime_that_is_not_positive_is_refused()
    {
        // Act
        var create = () => new CookieDeclaration("c", "purpose", ConsentCategory.Functional, TimeSpan.Zero);

        // Assert
        create.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("lifetime");
    }

    [Fact]
    public void A_cookie_matches_its_name_exactly_and_a_prefix_cookie_matches_every_name_that_starts_with_it()
    {
        // Arrange
        var named = new CookieDeclaration("theme", "purpose", ConsentCategory.Functional);
        var family = new CookieDeclaration("auth.", "purpose", ConsentCategory.StrictlyNecessary, isPrefix: true);

        // Act
        var namedMatches = new[] { named.Matches("theme"), named.Matches("theme2"), named.Matches("Theme") };
        var familyMatches = new[] { family.Matches("auth.0"), family.Matches("auth."), family.Matches("auth") };

        // Assert
        namedMatches.ShouldBe([true, false, false]);
        familyMatches.ShouldBe([true, true, false]);
    }

    [Theory]
    [InlineData("", "EU")]
    [InlineData("Umami", " ")]
    public void A_processor_without_a_name_or_region_is_refused(string name, string region)
    {
        // Act
        var create = () => new ProcessorDeclaration(name, region, selfHosted: true);

        // Assert
        create.ShouldThrow<ArgumentException>();
    }

    [Theory]
    [InlineData("/relative")]
    [InlineData("ftp://example.com/notice")]
    public void A_processor_notice_link_that_is_not_an_absolute_HTTP_address_is_refused(string link)
    {
        // Act
        var create = () => new ProcessorDeclaration("Umami", "EU", selfHosted: false, new Uri(link, UriKind.RelativeOrAbsolute));

        // Assert
        create.ShouldThrow<ArgumentException>().ParamName.ShouldBe("noticeLink");
    }

    [Fact]
    public void A_processor_keeps_what_it_declares()
    {
        // Act
        var processor = new ProcessorDeclaration("Umami", "EU", selfHosted: true, new Uri("https://example.com/privacy"));

        // Assert
        processor.Name.ShouldBe("Umami");
        processor.Region.ShouldBe("EU");
        processor.SelfHosted.ShouldBeTrue();
        processor.NoticeLink.ShouldBe(new Uri("https://example.com/privacy"));
    }

    [Fact]
    public void A_recipient_is_the_name_unless_stated_and_is_not_part_of_the_catalog_version()
    {
        // Arrange
        var unstated = new ProcessorDeclaration("Example Mailer Reports", "Northland", selfHosted: false);
        var stated = new ProcessorDeclaration("Example Mailer Reports", "Northland", selfHosted: false) { Recipient = "Example Mailer" };

        // Act
        var versions = new[] { unstated, stated }.Select(static processor => new PrivacyCatalog([Declarations.Variant(declared: processor)]).Version);
        var blank = () => new ProcessorDeclaration("Example Mailer", "Northland", selfHosted: false) { Recipient = " " };

        // Assert
        unstated.Recipient.ShouldBe("Example Mailer Reports");
        stated.Recipient.ShouldBe("Example Mailer");
        versions.Distinct().ShouldHaveSingleItem();
        blank.ShouldThrow<ArgumentException>().ParamName.ShouldBe("value");
    }
}
