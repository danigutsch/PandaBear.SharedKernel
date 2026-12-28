namespace SharedKernel.Testing.Web.Tests.Unit;

/// <summary>Tests that a style sheet whose width limits are not all named widths fails the assertion with the other values.</summary>
public sealed class StyleSheetAssertionsTests
{
    private static readonly string[] NamedWidths = ["var(--page)", "var(--form)"];

    [Fact]
    public void A_style_sheet_with_only_named_width_limits_passes()
    {
        // Arrange
        const string styleSheet = """
            :root { --page: 72rem; --form: 32rem; }
            main { max-width: var(--page); margin: 0 auto }
            form{max-width:var(--form)}
            .wide { MAX-WIDTH : var(--page) ; }
            """;

        // Act, Assert
        StyleSheetAssertions.AllWidthLimitsNamed(styleSheet, NamedWidths);
    }

    [Fact]
    public void Another_width_limit_fails_and_the_message_names_each_offending_value_once()
    {
        // Arrange
        const string styleSheet = """
            main { max-width: var(--page); }
            aside { max-width: 60rem; }
            nav { color: red; max-width: 720px }
            footer { max-width: 60rem; }
            """;

        // Act
        Action assert = () => StyleSheetAssertions.AllWidthLimitsNamed(styleSheet, NamedWidths);

        // Assert
        var message = assert.ShouldThrow<InvalidOperationException>().Message;
        message.ShouldContain("found '60rem', '720px'", StringComparison.Ordinal);
        message.ShouldContain("'var(--form)', 'var(--page)'", StringComparison.Ordinal);
    }

    [Fact]
    public void A_max_width_inside_a_media_or_container_query_is_not_a_width_limit()
    {
        // Arrange
        const string styleSheet = """
            @media (max-width: 600px) { main { max-width: var(--form); } }
            @media screen and ( max-width : 40em ) and (min-width: 20em) { main { padding: 0 } }
            @container card (max-width: 30rem) { p { margin: 0 } }
            """;

        // Act, Assert
        StyleSheetAssertions.AllWidthLimitsNamed(styleSheet, NamedWidths);
    }

    [Fact]
    public void A_comment_and_a_custom_property_that_mention_max_width_are_not_width_limits()
    {
        // Arrange
        const string styleSheet = """
            /* main { max-width: 900px; } */
            :root { --max-width: 900px; }
            main { max-width: var(--page); /* max-width: 100px; */ }
            """;

        // Act, Assert
        StyleSheetAssertions.AllWidthLimitsNamed(styleSheet, NamedWidths);
    }

    [Fact]
    public void A_style_sheet_without_a_width_limit_fails_instead_of_passing_unchecked()
    {
        // Arrange
        const string styleSheet = "@media (max-width: 600px) { main { padding: 0 } }";

        // Act
        Action assert = () => StyleSheetAssertions.AllWidthLimitsNamed(styleSheet, NamedWidths);

        // Assert
        assert.ShouldThrow<InvalidOperationException>().Message.ShouldContain("no 'max-width'", StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_arguments_are_rejected()
    {
        // Arrange
        Action noStyleSheet = () => StyleSheetAssertions.AllWidthLimitsNamed(null!, NamedWidths);
        Action noWidths = () => StyleSheetAssertions.AllWidthLimitsNamed("main { max-width: 1px }", null!);
        Action emptyWidths = () => StyleSheetAssertions.AllWidthLimitsNamed("main { max-width: 1px }", []);

        // Act, Assert
        _ = noStyleSheet.ShouldThrow<ArgumentNullException>();
        _ = noWidths.ShouldThrow<ArgumentNullException>();
        _ = emptyWidths.ShouldThrow<ArgumentException>();
    }
}
