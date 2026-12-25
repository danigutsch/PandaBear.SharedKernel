namespace SharedKernel.AI.Models.Tests.Unit;

/// <summary>Checks what makes settings usable.</summary>
public sealed class ModelProviderSettingsTests
{
    /// <summary>Every provider can be set up.</summary>
    [Theory]
    [InlineData(ModelProviderKind.Custom)]
    [InlineData(ModelProviderKind.Ollama)]
    [InlineData(ModelProviderKind.OpenRouter)]
    [InlineData(ModelProviderKind.Kilo)]
    [InlineData(ModelProviderKind.ZAi)]
    [InlineData(ModelProviderKind.Cloudflare)]
    public void Complete_settings_have_no_problem(ModelProviderKind kind)
    {
        // Act, Assert
        TestProviders.Settings(kind).Problems().ShouldBeEmpty();
        ModelProviderPreset.For(kind).Kind.ShouldBe(kind);
    }

    /// <summary>Prompts and keys travel over HTTPS. Only Ollama on this machine has no HTTPS.</summary>
    [Theory]
    [InlineData(ModelProviderKind.Custom, "https://models.example/v1", null)]
    [InlineData(ModelProviderKind.Custom, "http://models.example/v1", ModelProviderProblem.AddressNotSecure)]
    [InlineData(ModelProviderKind.Custom, "http://localhost:4000/v1", ModelProviderProblem.AddressNotSecure)]
    [InlineData(ModelProviderKind.Ollama, "http://127.0.0.1:11434/v1", null)]
    [InlineData(ModelProviderKind.Ollama, "http://[::1]:11434/v1", null)]
    [InlineData(ModelProviderKind.Ollama, "http://192.168.1.5:11434/v1", ModelProviderProblem.AddressNotLocal)]
    [InlineData(ModelProviderKind.Ollama, "http://localhost.example:11434/v1", ModelProviderProblem.AddressNotLocal)]
    [InlineData(ModelProviderKind.Ollama, "https://localhost:11434/v1", null)]
    [InlineData(ModelProviderKind.Ollama, "https://ollama.com/v1", ModelProviderProblem.AddressNotLocal)]
    [InlineData(ModelProviderKind.Custom, "ftp://models.example/v1", ModelProviderProblem.AddressNotSecure)]
    [InlineData(ModelProviderKind.Custom, "https://user:pass@models.example/v1", ModelProviderProblem.AddressInvalid)]
    [InlineData(ModelProviderKind.Custom, "https://models.example/v1?key=1", ModelProviderProblem.AddressInvalid)]
    [InlineData(ModelProviderKind.Custom, "https://models.example/v1#x", ModelProviderProblem.AddressInvalid)]
    [InlineData(ModelProviderKind.Custom, "/v1", ModelProviderProblem.AddressInvalid)]
    public void An_address_has_to_be_safe(ModelProviderKind kind, string address, ModelProviderProblem? expected)
    {
        // Arrange
        var settings = new ModelProviderSettings("one", kind) { Address = new Uri(address, UriKind.RelativeOrAbsolute), Models = [TestProviders.Model] };

        // Act
        var problems = settings.Problems();

        // Assert
        if (expected is null)
        {
            problems.ShouldBeEmpty();
        }
        else
        {
            problems.ShouldHaveSingleItem().ShouldBe(expected.Value);
        }
    }

    /// <summary>What is missing is named.</summary>
    [Fact]
    public void Missing_settings_are_named()
    {
        // Arrange
        var custom = new ModelProviderSettings("one", ModelProviderKind.Custom).Problems();
        var openRouter = new ModelProviderSettings("one", ModelProviderKind.OpenRouter).Problems();
        var cloudflare = new ModelProviderSettings("one", ModelProviderKind.Cloudflare) { Key = "k", Account = "../other" }.Problems();

        // Act
        var brokenKey = new ModelProviderSettings("one", ModelProviderKind.OpenRouter) { Key = "a\nb" }.Problems();

        // Assert
        custom.ShouldBe([ModelProviderProblem.AddressMissing, ModelProviderProblem.ModelsMissing]);
        openRouter.ShouldHaveSingleItem().ShouldBe(ModelProviderProblem.KeyMissing);
        cloudflare.ShouldHaveSingleItem().ShouldBe(ModelProviderProblem.AccountInvalid);
        brokenKey.ShouldHaveSingleItem().ShouldBe(ModelProviderProblem.KeyInvalid);
    }

    /// <summary>A key travels in a header, so it can have every visible ASCII character and nothing else.</summary>
    [Theory]
    [InlineData("!a~", true)]
    [InlineData("a b", false)]
    [InlineData("a\u007f", false)]
    [InlineData("\u00e4", false)]
    public void A_key_has_only_visible_characters(string key, bool isUsable)
    {
        // Arrange
        var settings = new ModelProviderSettings("one", ModelProviderKind.OpenRouter) { Key = key };

        // Act, Assert
        settings.Problems().ShouldBe(isUsable ? [] : [ModelProviderProblem.KeyInvalid]);
    }

    /// <summary>The account is a part of the address, so it must not lead anywhere else.</summary>
    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef", true)]
    [InlineData("0123456789abcdef0123456789abcde", false)]
    [InlineData("0123456789abcdef0123456789abcd/.", false)]
    public void An_account_has_32_hexadecimal_digits(string account, bool isUsable)
    {
        // Arrange
        var settings = new ModelProviderSettings("one", ModelProviderKind.Cloudflare) { Key = "k", Account = account };

        // Act, Assert
        settings.Problems().ShouldBe(isUsable ? [] : [ModelProviderProblem.AccountInvalid]);
    }

    /// <summary>A time limit that no timer can measure would fail with every request.</summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(-5, false)]
    [InlineData(1, true)]
    [InlineData(24 * 60 * 60, true)]
    [InlineData((24 * 60 * 60) + 1, false)]
    public void A_time_limit_has_to_be_usable(int seconds, bool isUsable)
    {
        // Arrange
        var settings = new ModelProviderSettings("one", ModelProviderKind.Kilo) { Timeout = TimeSpan.FromSeconds(seconds) };

        // Act, Assert
        settings.Problems().ShouldBe(isUsable ? [] : [ModelProviderProblem.TimeoutInvalid]);
    }

    /// <summary>A provider outside the list is an argument error, not a missing element.</summary>
    [Fact]
    public void A_provider_that_is_not_known_has_no_preset()
    {
        // Arrange
        var unknown = (ModelProviderKind)int.MaxValue;

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentOutOfRangeException>((Func<object?>)(() => ModelProviderPreset.For(unknown)));

        // Assert
        exception.ParamName.ShouldBe("kind");
        exception.ActualValue.ShouldBe(unknown);
        exception.Message.ShouldStartWith("The provider is not known.", StringComparison.Ordinal);
    }

    /// <summary>Broken settings cannot be used, and the message does not show the key.</summary>
    [Fact]
    public void A_provider_refuses_broken_settings()
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler();
        var settings = new ModelProviderSettings("one", ModelProviderKind.Custom) { Key = TestProviders.Key };

        // Act
        Action act = () => TestProviders.Create(settings, handler);

        // Assert
        act.ShouldThrow<ArgumentException>().Message.ShouldNotContain(TestProviders.Key, StringComparison.Ordinal);
    }
}
