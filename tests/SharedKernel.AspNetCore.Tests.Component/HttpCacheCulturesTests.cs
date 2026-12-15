using Microsoft.AspNetCore.Http;
using SharedKernel.HttpCaching.AspNetCore;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>Tests the configurable culture list and the query rewrite that gives each culture one cache key.</summary>
public sealed class HttpCacheCulturesTests
{
    private static readonly HttpCacheCultures Cultures = new(["en-US", "pt-BR"]);

    [Theory]
    [InlineData("en-US", "en-US")]
    [InlineData("EN-us", "en-US")]
    [InlineData(" en ", "en-US")]
    [InlineData("pt", "pt-BR")]
    [InlineData("PT-br", "pt-BR")]
    [InlineData("fr", null)]
    [InlineData("en-GB", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Normalize_maps_a_culture_or_language_to_the_supported_canonical_value(string? input, string? expected)
    {
        // Act
        var canonical = Cultures.Normalize(input);

        // Assert
        canonical.ShouldBe(expected);
    }

    [Fact]
    public void The_supported_cultures_are_the_ones_the_application_states()
    {
        // Arrange
        var cultures = new HttpCacheCultures(["de-DE", "en-GB"]);

        // Act
        var german = cultures.Normalize("de");
        var british = cultures.Normalize("EN");
        var american = cultures.Normalize("en-US");

        // Assert
        german.ShouldBe("de-DE");
        british.ShouldBe("en-GB");
        american.ShouldBeNull();
    }

    [Fact]
    public void A_bare_language_means_the_first_listed_culture_of_that_language()
    {
        // Arrange
        var cultures = new HttpCacheCultures(["pt-BR", "pt-PT"]);

        // Act
        var language = cultures.Normalize("pt");
        var second = cultures.Normalize("pt-pt");

        // Assert
        language.ShouldBe("pt-BR");
        second.ShouldBe("pt-PT");
    }

    [Fact]
    public void A_culture_without_a_region_is_its_own_language()
    {
        // Arrange
        var cultures = new HttpCacheCultures(["pt", "en"]);

        // Act
        var normalized = cultures.Normalize("PT");

        // Assert
        normalized.ShouldBe("pt");
    }

    [Fact]
    public void An_empty_list_a_blank_culture_and_a_repeated_culture_are_refused()
    {
        // Act
        Action empty = () => _ = new HttpCacheCultures([]);
        Action blank = () => _ = new HttpCacheCultures(["en-US", " "]);
        Action repeated = () => _ = new HttpCacheCultures(["en-US", "EN-us"]);
        Action missing = () => _ = new HttpCacheCultures(null!);

        // Assert
        empty.ShouldThrow<ArgumentException>();
        blank.ShouldThrow<ArgumentException>();
        repeated.ShouldThrow<ArgumentException>();
        missing.ShouldThrow<ArgumentNullException>();
    }

    [Theory]
    [InlineData("?culture=EN", "?culture=en-US")]
    [InlineData("?culture=pt-br&page=2", "?page=2&culture=pt-BR")]
    [InlineData("?page=2&culture=fr", "?page=2&culture=invalid")]
    [InlineData("?culture=fr&language=en", "?culture=invalid")]
    [InlineData("?language=pt", "?culture=pt-BR")]
    [InlineData("?culture=&language=pt", "?culture=pt-BR")]
    [InlineData("?culture=en&language=pt", "?culture=en-US")]
    [InlineData("?language=xx", "?culture=invalid")]
    [InlineData("?culture=", "")]
    [InlineData("?page=1", "?page=1")]
    public void The_query_is_rewritten_so_each_supported_culture_has_one_cache_key(string query, string expected)
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString(query);

        // Act
        Cultures.NormalizeQueryAliases(context, "culture", "language", "invalid");

        // Assert
        context.Request.QueryString.Value.ShouldBe(expected);
    }

    [Fact]
    public void Without_an_invalid_value_an_unsupported_culture_is_dropped()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString("?culture=fr&page=1");

        // Act
        Cultures.NormalizeQueryAliases(context, "culture");

        // Assert
        context.Request.QueryString.Value.ShouldBe("?page=1");
    }

    [Fact]
    public void Without_a_language_key_the_language_parameter_is_an_ordinary_parameter()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString("?language=pt&culture=en");

        // Act
        Cultures.NormalizeQueryAliases(context, "culture");

        // Assert
        context.Request.QueryString.Value.ShouldBe("?language=pt&culture=en-US");
    }

    [Fact]
    public void Repeated_parameters_keep_their_order_and_values()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString("?tag=a&culture=en&tag=b");

        // Act
        Cultures.NormalizeQueryAliases(context, "culture", "language", "invalid");

        // Assert
        context.Request.QueryString.Value.ShouldBe("?tag=a&tag=b&culture=en-US");
    }

    [Fact]
    public void Invalid_arguments_are_refused()
    {
        // Arrange
        var context = new DefaultHttpContext();

        // Act
        Action noContext = () => Cultures.NormalizeQueryAliases(null!, "culture");
        Action blankCulture = () => Cultures.NormalizeQueryAliases(context, " ");
        Action blankLanguage = () => Cultures.NormalizeQueryAliases(context, "culture", " ");

        // Assert
        noContext.ShouldThrow<ArgumentNullException>();
        blankCulture.ShouldThrow<ArgumentException>();
        blankLanguage.ShouldThrow<ArgumentException>();
    }
}
