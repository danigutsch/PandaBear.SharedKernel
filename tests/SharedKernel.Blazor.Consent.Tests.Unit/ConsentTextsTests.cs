using System.Globalization;
using System.Reflection;
using System.Resources;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Tests the shipped texts, their replacement and the resource files that hold them.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class ConsentTextsTests
{
    private static readonly Assembly Package = typeof(ConsentTexts).Assembly;

    [Theory]
    [InlineData("en")]
    [InlineData("pt-BR")]
    public void Every_key_has_its_own_text_in_each_shipped_language_and_the_files_hold_no_other_key(string culture)
    {
        // Arrange
        var info = new CultureInfo(culture);
        var manager = new ResourceManager("SharedKernel.Blazor.Consent.Resources.ConsentTexts", Package);

        // Act
        var set = manager.GetResourceSet(culture == "en" ? CultureInfo.InvariantCulture : info, createIfNotExists: true, tryParents: false);

        // Assert
        var present = set.ShouldNotBeNull().Cast<System.Collections.DictionaryEntry>().Select(entry => (string)entry.Key).ToArray();
        present.ShouldBeEquivalentTo([.. ConsentTexts.Keys]);
        ConsentTexts.Keys.ShouldAllSatisfy(key => string.IsNullOrWhiteSpace(ConsentTexts.For(info).Get(key)).ShouldBeFalse("every key has a text"));
    }

    [Fact]
    public void Portuguese_does_not_repeat_the_english_words_it_translates()
    {
        // Arrange
        var english = ConsentTexts.For(new CultureInfo("en"));
        var portuguese = ConsentTexts.For(new CultureInfo("pt-BR"));

        // Act
        var same = ConsentTexts.Keys.Where(key => english.Get(key) == portuguese.Get(key)).ToArray();

        // Assert
        same.ShouldBeEquivalentTo("PolicyCookiesCaption", "Category.Marketing.Name");
    }

    [Fact]
    public void A_replacement_with_an_unknown_key_is_refused()
    {
        // Act
        var create = () => ConsentTexts.For(new CultureInfo("en"), new Dictionary<string, string> { ["AcceptAl"] = "Yes" });

        // Assert
        var failure = create.ShouldThrow<ArgumentException>();
        failure.ParamName.ShouldBe("replacements");
    }

    [Fact]
    public void A_blank_replacement_is_refused()
    {
        // Act
        var create = () => ConsentTexts.For(new CultureInfo("en"), new Dictionary<string, string> { ["AcceptAll"] = " " });

        // Assert
        var failure = create.ShouldThrow<ArgumentException>();
        failure.ParamName.ShouldBe("replacements");
    }

    [Fact]
    public void A_missing_culture_is_refused()
    {
        // Act
        var create = () => ConsentTexts.For(null!);

        // Assert
        var failure = create.ShouldThrow<ArgumentNullException>();
        failure.ParamName.ShouldBe("culture");
    }

    [Fact]
    public void An_unknown_key_is_refused_when_reading()
    {
        // Arrange
        var texts = ConsentTexts.For(new CultureInfo("en"));

        // Act
        var read = () => texts.Get("Nope");

        // Assert
        var failure = read.ShouldThrow<ArgumentException>();
        failure.ParamName.ShouldBe("key");
    }

    [Fact]
    public void A_category_that_is_not_defined_is_refused()
    {
        // Arrange
        var texts = ConsentTexts.For(new CultureInfo("en"));

        // Act
        var read = () => texts.CategoryName((ConsentCategory)99);

        // Assert
        var failure = read.ShouldThrow<ArgumentOutOfRangeException>();
        failure.ParamName.ShouldBe("category");
    }

    [Fact]
    public void Placeholders_are_filled_in_the_culture_of_the_texts()
    {
        // Arrange
        var texts = ConsentTexts.For(new CultureInfo("pt-BR"));

        // Act
        var status = texts.Format("CurrentStatusGranted", "Análise");

        // Assert
        status.ShouldBe("No momento você permite: Análise.");
    }

    [Fact]
    public void A_replacement_wins_over_the_shipped_text()
    {
        // Arrange
        var texts = ConsentTexts.For(new CultureInfo("pt-BR"), new Dictionary<string, string> { ["Choose"] = "Personalizar" });

        // Act
        var word = texts.Get("Choose");

        // Assert
        word.ShouldBe("Personalizar");
    }

    [Fact]
    public void An_application_supplies_the_texts_of_its_own_declarations()
    {
        // Arrange
        var texts = ConsentTexts.For(new CultureInfo("pt-BR"), declaredTexts: new Dictionary<string, string> { ["Counts visits."] = "Conta visitas." });

        // Act
        var own = texts.DeclaredText("Counts visits.");
        var unknown = texts.DeclaredText("Shows advertisements.");

        // Assert
        own.ShouldBe("Conta visitas.");
        unknown.ShouldBe("Shows advertisements.", userMessage: "a text without a translation is shown as declared");
    }

    [Fact]
    public void A_shipped_declaration_text_is_replaced_by_key_or_by_its_declared_words()
    {
        // Arrange
        var byKey = ConsentTexts.For(new CultureInfo("en"), new Dictionary<string, string> { ["Declaration.Data.PageAddress"] = "address of the page" });
        var byWords = ConsentTexts.For(new CultureInfo("en"), declaredTexts: new Dictionary<string, string> { ["page address"] = "the page you visit" });

        // Act
        var first = byKey.DeclaredText("page address");
        var second = byWords.DeclaredText("page address");

        // Assert
        first.ShouldBe("address of the page");
        second.ShouldBe("the page you visit");
    }

    [Fact]
    public void A_blank_text_of_a_declaration_is_refused()
    {
        // Act
        var create = () => ConsentTexts.For(new CultureInfo("en"), declaredTexts: new Dictionary<string, string> { ["Counts visits."] = " " });

        // Assert
        create.ShouldThrow<ArgumentException>().ParamName.ShouldBe("declaredTexts");
    }
}
