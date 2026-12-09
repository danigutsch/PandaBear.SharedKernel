using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Resolves native VictoriaMetrics substitutions without exposing arbitrary process environment variables.</summary>
internal static partial class ScrapeSubstitutions
{
    /// <summary>Checks substitutions in parsed YAML values while leaving comments outside the credential contract.</summary>
    /// <exception cref="FormatException">An authentication setting or substitution is undeclared.</exception>
    internal static void Validate(JsonNode? node, IReadOnlyDictionary<string, MetricsScrapeCredential> variables, IReadOnlyDictionary<string, string> usernames, bool basicAuth = false, bool username = false)
    {
        switch (node)
        {
            case JsonObject mapping:
                foreach (var (key, value) in mapping)
                {
                    if (key is "credentials" or "password" or "bearer_token" or "client_secret"
                        && (value is not JsonValue literal || !literal.TryGetValue<string>(out var text)
                            || !variables.Values.Any(binding => text == "%{" + binding.Variable + "}")))
                    {
                        throw new FormatException("Expected a declared secret selector in the native authentication settings.");
                    }

                    Validate(value, variables, usernames, key == "basic_auth", basicAuth && key == "username");
                }

                break;
            case JsonArray sequence:
                foreach (var value in sequence)
                {
                    Validate(value, variables, usernames);
                }

                break;
            case JsonValue scalar when scalar.TryGetValue<string>(out var text):
                if (Substitution().Matches(text).Any(match => !variables.ContainsKey(match.Groups[1].Value)
                    && !(username && text == match.Value && usernames.ContainsKey(match.Groups[1].Value))))
                {
                    throw new FormatException("Undeclared native substitution.");
                }

                break;
        }
    }

    /// <summary>Maps the site's variable names to provider-owned container environment variable names.</summary>
    internal static string Expand(string text, IReadOnlyDictionary<string, MetricsScrapeCredential> variables, IReadOnlyDictionary<string, string> usernames)
        => Substitution().Replace(text, match => variables.TryGetValue(match.Groups[1].Value, out var reference)
            ? "%{SITE_SCRAPE_" + reference.Password.ComposeVariable + "}" : usernames.ContainsKey(match.Groups[1].Value) ? "%{SITE_USERNAME_" + match.Groups[1].Value + "}" : match.Value);

    [GeneratedRegex(@"%\{([^{}\r\n]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex Substitution();
}
