using Microsoft.Extensions.Configuration;
using SharedKernel.Testing;

namespace SharedKernel.AI.Tests.Unit;

/// <summary>Tests that the provider endpoint must use HTTPS unless the host allows HTTP, and that errors never echo the value.</summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.ImageTextGenerationCapability)]
public sealed class LiteLlmEndpointTests
{
    private const string Key = "AI:ImageText:LiteLlm:Endpoint";

    [Fact]
    public void Parse_accepts_an_absolute_https_endpoint()
    {
        // Arrange
        const string value = "https://litellm.example/base";

        // Act
        var endpoint = LiteLlmEndpoint.Parse(value, Key, allowInsecureHttp: false);

        // Assert
        endpoint.ShouldBe(new Uri(value));
    }

    [Fact]
    public void Parse_accepts_HTTP_only_when_the_host_allows_it()
    {
        // Arrange
        const string value = "http://localhost:4000";

        // Act
        var endpoint = LiteLlmEndpoint.Parse(value, Key, allowInsecureHttp: true);
        var refused = Record.Exception(() => LiteLlmEndpoint.Parse(value, Key, allowInsecureHttp: false));

        // Assert
        endpoint.ShouldBe(new Uri(value));
        var failure = refused.ShouldBeOfType<InvalidOperationException>();
        failure.Message.ShouldBe($"Configuration value '{Key}' must use HTTPS.", "the message names the key and never the value");
    }

    [Theory]
    [InlineData("ftp://litellm.example/secret-path")]
    [InlineData("file:///etc/secret")]
    public void Parse_rejects_other_schemes_without_echoing_the_value(string value)
    {
        // Arrange
        Func<object?> parse = () => LiteLlmEndpoint.Parse(value, Key, allowInsecureHttp: true);

        // Act
        var failure = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldBe($"Configuration value '{Key}' must use HTTPS or HTTP.", "the message names the key and never the value");
    }

    [Fact]
    public void Parse_rejects_a_relative_URI_without_echoing_the_value()
    {
        // Arrange
        Func<object?> parse = () => LiteLlmEndpoint.Parse("not-a-uri-with-secret", Key, allowInsecureHttp: false);

        // Act
        var failure = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldBe($"Configuration value '{Key}' must be an absolute URI.", "the message names the key and never the value");
    }

    [Fact]
    public void Parse_requires_a_value_and_a_key()
    {
        // Arrange
        Func<object?> withoutValue = () => LiteLlmEndpoint.Parse(" ", Key, allowInsecureHttp: false);
        Func<object?> withoutKey = () => LiteLlmEndpoint.Parse("https://litellm.example", "", allowInsecureHttp: false);

        // Act, Assert
        withoutValue.ShouldThrow<ArgumentException>().ParamName.ShouldBe("value");
        withoutKey.ShouldThrow<ArgumentException>().ParamName.ShouldBe("configurationKey");
    }

    [Fact]
    public void ReadOptions_reads_the_section()
    {
        // Arrange
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [Key] = "https://litellm.example",
            ["AI:ImageText:LiteLlm:ApiKey"] = "key",
            ["AI:ImageText:LiteLlm:Model"] = "vision",
            ["AI:ImageText:LiteLlm:ChatCompletionsPath"] = "/custom",
            ["AI:ImageText:LiteLlm:MaxImageBytes"] = "1024",
        }).Build();

        // Act
        var options = LiteLlmEndpoint.ReadOptions(configuration, allowInsecureHttp: false);

        // Assert
        options.ShouldBe(new LiteLlmImageTextGeneratorOptions
        {
            Endpoint = new Uri("https://litellm.example"),
            ApiKey = "key",
            Model = "vision",
            ChatCompletionsPath = "/custom",
            MaxImageBytes = 1024,
        });
    }

    [Fact]
    public void ReadOptions_keeps_defaults_and_no_endpoint_when_the_section_is_empty()
    {
        // Arrange
        var configuration = new ConfigurationBuilder().Build();

        // Act
        var options = LiteLlmEndpoint.ReadOptions(configuration, allowInsecureHttp: false);

        // Assert
        options.ShouldBe(new LiteLlmImageTextGeneratorOptions());
    }

    [Fact]
    public void ReadOptions_rejects_an_insecure_endpoint_and_a_missing_configuration()
    {
        // Arrange
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [Key] = "http://litellm.example" }).Build();
        Func<object?> insecure = () => LiteLlmEndpoint.ReadOptions(configuration, allowInsecureHttp: false);
        Func<object?> withoutConfiguration = () => LiteLlmEndpoint.ReadOptions(null!, allowInsecureHttp: false);

        // Act, Assert
        insecure.ShouldThrow<InvalidOperationException>();
        withoutConfiguration.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("configuration");
    }
}
