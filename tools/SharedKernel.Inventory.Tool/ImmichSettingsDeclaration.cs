using System.Text.Json.Nodes;
using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>The server settings that the declaration holds, section by section, as the JSON that Immich stores them in.</summary>
/// <param name="Want">The declared sections; every key listed is converged and every key not listed is left alone.</param>
/// <param name="ClientSecretRef">The name of the environment variable that holds the OAuth client secret, or <see langword="null"/> when no secret is managed.</param>
internal sealed record ImmichSettingsDeclaration(JsonObject Want, string? ClientSecretRef)
{
    private const int MaxDepth = 4;
    private const int MaxLeaves = 200;
    private const string SecretKey = "clientSecretRef";
    private static readonly string[] Sections = ["oauth", "storageTemplate", "passwordLogin", "backup", "machineLearning", "ffmpeg", "job"];

    /// <summary>Gets the declaration of no settings.</summary>
    internal static ImmichSettingsDeclaration Empty { get; } = new(new JsonObject(), null);

    /// <summary>Reads the <c>settings</c> section.</summary>
    /// <exception cref="FormatException">A section is unknown, a value is null, nested too deep or a credential, or the local password sign-in is declared off.</exception>
    internal static ImmichSettingsDeclaration Read(YamlValue node)
    {
        var fields = Fields(node, [], Sections);
        var want = new JsonObject();
        var leaves = 0;
        foreach (var (name, value) in fields)
        {
            if (HomeAssistantYamlJson.Convert(value) is not JsonObject section || section.Count == 0)
            {
                throw new FormatException("A settings section must be a nonempty mapping.");
            }

            leaves += Check(section, 1);
            want[name] = section;
        }

        if (leaves > MaxLeaves)
        {
            throw new FormatException("The settings declare too many values.");
        }

        // Immich has one global switch for the local sign-in form, and the break-glass administrator signs in with it: off would lock that identity out.
        if (want["passwordLogin"] is JsonObject login && login["enabled"] is JsonValue enabled && enabled.TryGetValue<bool>(out var on) && !on)
        {
            throw new FormatException("passwordLogin.enabled must not be false: the break-glass administrator signs in with it.");
        }

        return new(want, ExtractSecretReference(want));
    }

    private static string? ExtractSecretReference(JsonObject want)
    {
        if (want["oauth"] is not JsonObject oauth || !oauth.Remove(SecretKey, out var node))
        {
            return null;
        }

        return node is JsonValue value && value.TryGetValue<string>(out var reference) && !string.IsNullOrWhiteSpace(reference) && !reference.Contains('=', StringComparison.Ordinal)
            && !reference.Any(char.IsWhiteSpace) && reference.Length <= 128 ? reference : throw new FormatException("A credential must be named by an environment variable, never held by the declaration.");
    }

    private static int Check(JsonObject section, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new FormatException("The settings nest too deeply.");
        }

        var leaves = 0;
        foreach (var (key, value) in section)
        {
            if (key.Length > 64 || !key.All(static c => char.IsAsciiLetterOrDigit(c)) || (key != SecretKey && (key.Contains("secret", StringComparison.OrdinalIgnoreCase) || key.Contains("password", StringComparison.OrdinalIgnoreCase)
                || key.Contains("apikey", StringComparison.OrdinalIgnoreCase))))
            {
                throw new FormatException("A settings key is invalid or names a credential; credentials are only named by an environment variable.");
            }

            leaves += value switch
            {
                JsonObject nested when nested.Count > 0 => Check(nested, depth + 1),
                JsonArray array when array.All(static item => item is JsonValue) && array.Count > 0 => array.Count,
                JsonValue => 1,
                _ => throw new FormatException("A settings value must be a scalar, a nonempty list of scalars or a nonempty mapping.")
            };
        }

        return leaves;
    }
}
