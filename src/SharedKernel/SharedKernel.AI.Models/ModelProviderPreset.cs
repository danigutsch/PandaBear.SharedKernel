namespace SharedKernel.AI.Models;

/// <summary>What this package knows about a provider.</summary>
/// <param name="Kind">The provider.</param>
/// <param name="Name">The name to show.</param>
/// <param name="Address">Where its API starts, or <see langword="null"/> when the settings have to say it.</param>
/// <param name="Format">The format that requests use, unless the settings can choose it.</param>
/// <param name="NeedsKey">Whether it cannot be used without a key.</param>
/// <param name="Policy">Where the provider explains what happens to prompts, or <see langword="null"/> when there is no such page.</param>
/// <param name="PolicyCheckedOn">The day on which the policy was last read for this package.</param>
public sealed record ModelProviderPreset(
    ModelProviderKind Kind, string Name, Uri? Address, ModelFormat Format, bool NeedsKey, Uri? Policy, DateOnly? PolicyCheckedOn)
{
    private static readonly DateOnly Checked = new(2026, 12, 19);

    /// <summary>Gets every provider that this package knows.</summary>
    public static IReadOnlyList<ModelProviderPreset> All { get; } =
    [
        new(ModelProviderKind.Ollama, "Ollama", new Uri("http://localhost:11434/v1/"), ModelFormat.OpenResponses, false, null, null),
        new(ModelProviderKind.OpenRouter, "OpenRouter", new Uri("https://openrouter.ai/api/v1/"), ModelFormat.OpenResponses, true,
            new Uri("https://openrouter.ai/docs/guides/features/zdr"), Checked),
        new(ModelProviderKind.Kilo, "Kilo Gateway", new Uri("https://ai-gateway.kilo.ai/api/v1/"), ModelFormat.ChatCompletions, false,
            new Uri("https://kilo.ai/docs/gateway/models-and-providers"), Checked),
        new(ModelProviderKind.ZAi, "Z.ai", new Uri("https://api.z.ai/api/paas/v4/"), ModelFormat.ChatCompletions, true,
            new Uri("https://docs.z.ai/legal-agreement/privacy-policy"), Checked),
        new(ModelProviderKind.Cloudflare, "Cloudflare Workers AI", new Uri("https://api.cloudflare.com/client/v4/accounts/"), ModelFormat.ChatCompletions, true,
            new Uri("https://developers.cloudflare.com/workers-ai/platform/data-usage/"), Checked),
        new(ModelProviderKind.Custom, "Custom", null, ModelFormat.OpenResponses, false, null, null),
    ];

    /// <summary>Finds what this package knows about a provider.</summary>
    /// <param name="kind">The provider.</param>
    /// <returns>The preset.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a known provider.</exception>
    public static ModelProviderPreset For(ModelProviderKind kind)
        => All.FirstOrDefault(preset => preset.Kind == kind) ?? throw new ArgumentOutOfRangeException(nameof(kind), kind, "The provider is not known.");
}
