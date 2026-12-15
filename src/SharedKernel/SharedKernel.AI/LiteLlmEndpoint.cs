using Microsoft.Extensions.Configuration;

namespace SharedKernel.AI;

/// <summary>
/// Reads the LiteLLM provider settings from configuration and enforces that the provider key only travels over HTTPS.
/// </summary>
public static class LiteLlmEndpoint
{

    /// <summary>
    /// Parses a configured provider endpoint. The provider key travels to it, so it must be an absolute HTTPS URI; plain HTTP
    /// is accepted only when the caller allows it, which a host does for local development.
    /// </summary>
    /// <param name="value">The configured endpoint text.</param>
    /// <param name="configurationKey">The configuration key to name in an error. The value itself is never echoed.</param>
    /// <param name="allowInsecureHttp"><see langword="true"/> to accept an absolute HTTP URI as well.</param>
    /// <returns>The absolute endpoint.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="value"/> or <paramref name="configurationKey"/> is blank.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the value is not an absolute URI or its scheme is not allowed.</exception>
    public static Uri Parse(string value, string configurationKey, bool allowInsecureHttp)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        ArgumentException.ThrowIfNullOrWhiteSpace(configurationKey);

        if (!Uri.TryCreate(value, UriKind.Absolute, out var endpoint))
        {
            throw new InvalidOperationException($"Configuration value '{configurationKey}' must be an absolute URI.");
        }

        var isHttps = string.Equals(endpoint.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal);
        var isAllowedHttp = allowInsecureHttp && string.Equals(endpoint.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal);

        return isHttps || isAllowedHttp
            ? endpoint
            : throw new InvalidOperationException(
                allowInsecureHttp
                    ? $"Configuration value '{configurationKey}' must use HTTPS or HTTP."
                    : $"Configuration value '{configurationKey}' must use HTTPS.");
    }

    /// <summary>
    /// Reads <see cref="LiteLlmImageTextGeneratorOptions"/> from the <see cref="LiteLlmImageTextGeneratorOptions.SectionName"/> section.
    /// A missing endpoint leaves <see cref="LiteLlmImageTextGeneratorOptions.Endpoint"/> unset, so the host can run without the provider.
    /// </summary>
    /// <param name="configuration">The configuration to read.</param>
    /// <param name="allowInsecureHttp"><see langword="true"/> to accept an HTTP endpoint, such as in Development.</param>
    /// <returns>The options.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="configuration"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the configured endpoint is not an allowed absolute URI.</exception>
    public static LiteLlmImageTextGeneratorOptions ReadOptions(IConfiguration configuration, bool allowInsecureHttp)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var section = configuration.GetSection(LiteLlmImageTextGeneratorOptions.SectionName);
        var endpointValue = section[nameof(LiteLlmImageTextGeneratorOptions.Endpoint)];
        var endpointKey = $"{LiteLlmImageTextGeneratorOptions.SectionName}:{nameof(LiteLlmImageTextGeneratorOptions.Endpoint)}";
        var defaults = new LiteLlmImageTextGeneratorOptions();

        return new LiteLlmImageTextGeneratorOptions
        {
            Endpoint = string.IsNullOrWhiteSpace(endpointValue) ? null : Parse(endpointValue, endpointKey, allowInsecureHttp),
            ApiKey = section[nameof(LiteLlmImageTextGeneratorOptions.ApiKey)],
            Model = section[nameof(LiteLlmImageTextGeneratorOptions.Model)],
            ChatCompletionsPath = section[nameof(LiteLlmImageTextGeneratorOptions.ChatCompletionsPath)] ?? defaults.ChatCompletionsPath,
            MaxImageBytes = int.TryParse(section[nameof(LiteLlmImageTextGeneratorOptions.MaxImageBytes)], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var maxImageBytes)
                ? maxImageBytes
                : defaults.MaxImageBytes,
        };
    }
}
