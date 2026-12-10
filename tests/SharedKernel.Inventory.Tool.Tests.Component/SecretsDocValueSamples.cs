using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Parses single YAML values for the secrets document value tests.</summary>
internal static class SecretsDocValueSamples
{
    /// <summary>Parses a mapping document.</summary>
    internal static YamlValue Entry(string text) => YamlDocument.ResolveAliases(YamlDocument.Read(text));

    /// <summary>Judges the value of <c>v</c> with the truthiness rule.</summary>
    internal static bool Truthy(string value) => SecretsDocValue.IsTruthy(SecretsDocValue.Find(Entry("v: " + value), "v"));

    /// <summary>Judges the value of <c>v</c> with the false rule.</summary>
    internal static bool False(string value) => SecretsDocValue.IsFalse(SecretsDocValue.Find(Entry("v: " + value), "v"));

    /// <summary>Reads the value of <c>v</c> as text named <c>field</c>.</summary>
    internal static string Text(string value) => SecretsDocValue.Text(SecretsDocValue.Find(Entry("v: " + value), "v"), "field");
}
