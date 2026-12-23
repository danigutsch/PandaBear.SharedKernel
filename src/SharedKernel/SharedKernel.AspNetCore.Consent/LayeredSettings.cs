using Microsoft.Extensions.Configuration;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>
/// The same place in several configuration sections, the most specific first and the base last. A text comes from the first section that
/// has one that is not blank; which entries exist is up to the base alone.
/// </summary>
/// <param name="layers">The sections.</param>
internal sealed class LayeredSettings(IReadOnlyList<IConfigurationSection> layers)
{
    /// <summary>Gets the path of the section that supplies <see cref="Text"/>, or of the base when none does.</summary>
    public string Path => Source.Path;

    /// <summary>Gets the trimmed text, or <see langword="null"/> when it is missing or blank.</summary>
    public string? Text => string.IsNullOrWhiteSpace(Source.Value) ? null : Source.Value.Trim();

    /// <summary>Gets a value indicating whether the base has the section.</summary>
    public bool Exists => layers[^1].Exists();

    /// <summary>Gets the entries of the base, each with its counterparts.</summary>
    public IEnumerable<LayeredSettings> Children => layers[^1].GetChildren().Select(child => this[child.Key]);

    private IConfigurationSection Source => layers.FirstOrDefault(static layer => !string.IsNullOrWhiteSpace(layer.Value)) ?? layers[^1];

    /// <summary>Gets a setting below this one.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The setting.</returns>
    public LayeredSettings this[string key] => new([.. layers.Select(layer => layer.GetSection(key))]);
}
