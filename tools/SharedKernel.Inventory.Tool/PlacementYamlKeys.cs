using System.Globalization;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Finds the service names that a YAML 1.1 consumer would read as something other than text.</summary>
internal static class PlacementYamlKeys
{
    private static readonly string[] Words = ["y", "Y", "yes", "Yes", "YES", "n", "N", "no", "No", "NO", "true", "True", "TRUE", "false", "False", "FALSE", "on", "On", "ON", "off", "Off", "OFF", "null", "Null", "NULL", "~"];

    /// <summary>Returns why an unquoted key is not a service name.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The refusal, or <see langword="null"/> when the key is quoted or is plainly text.</returns>
    internal static string? Ambiguous(YamlValue key)
    {
        if (!key.IsPlain)
        {
            return null;
        }

        var kind = Words.Contains(key.Text) ? "a boolean or null"
            : double.TryParse(key.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out _) ? "a number"
            : null;
        return kind is null ? null : $"facts key '{key.Text}' is not a service name - YAML reads it as {kind}; quote it";
    }
}
