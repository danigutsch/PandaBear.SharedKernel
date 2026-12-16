namespace SharedKernel.LoadTesting;

/// <summary>Reads the secrets of a scenario from the host environment and keeps their values out of messages.</summary>
internal static class ScenarioSecrets
{
    private const string Redacted = "[redacted]";

    /// <summary>
    /// Reads each secret of <paramref name="scenario"/> from the environment variable that it names, in the ordinal order of
    /// the script variable names.
    /// </summary>
    /// <exception cref="InvalidOperationException">A named host variable is missing or white space. The message names the variables, never a value.</exception>
    public static List<KeyValuePair<string, string>> Resolve(ScenarioConfiguration scenario, IReadOnlyDictionary<string, string> environment)
    {
        var secrets = new List<KeyValuePair<string, string>>();
        foreach (var (variable, source) in (scenario.SecretEnvironment ?? []).OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            var value = environment.GetValueOrDefault(source);
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException($"{source} is required: it holds the secret {variable} of scenario {scenario.Name}.");
            }

            secrets.Add(new(variable, value));
        }

        return secrets;
    }

    /// <summary>Replaces each secret value in <paramref name="message"/> with <c>[redacted]</c>.</summary>
    public static string Redact(string message, IEnumerable<KeyValuePair<string, string>> secrets) =>
        secrets.Aggregate(message, static (text, secret) => text.Replace(secret.Value, Redacted, StringComparison.Ordinal));
}
