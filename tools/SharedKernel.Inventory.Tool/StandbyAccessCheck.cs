using SharedKernel.IO;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Judges what the standby host publishes against its declared policy, in both directions: every entry must match the bind it names, and every published
/// bind must have an entry. The coverage half is how a port that nobody declared, a watchdog with no authentication or a service taking cleartext
/// credentials on every address, gets onto a host unnoticed.
/// </summary>
internal sealed partial class StandbyAccessCheck(StandbyAccessDeclaration declaration, StandbyAccessObservation observation)
{
    /// <summary>Returns the verdicts of every entry, then those of the coverage of every published bind.</summary>
    public async Task<IReadOnlyList<SmokeVerdict>> Run(CancellationToken ct)
    {
        var verdicts = new List<SmokeVerdict>();
        foreach (var (name, node) in declaration.Policy)
        {
            verdicts.Add(await Entry(name, node, ct).ConfigureAwait(false));
        }

        verdicts.AddRange(Coverage());
        return verdicts;
    }

    /// <summary>Says that a bare port means every address, instead of comparing shorthand.</summary>
    public static string Normalise(string bind) => bind.StartsWith(':', StringComparison.Ordinal) ? "0.0.0.0" + bind : bind;

    private async Task<SmokeVerdict> Entry(string name, JsonNode? node, CancellationToken ct)
    {
        if (node is not JsonObject entry)
        {
            return SmokeVerdict.Fail($"policy {name}: policy entry is not a mapping");
        }

        var early = Statement(entry);
        if (early is not null)
        {
            return SmokeVerdict.Fail($"policy {name}: {early}");
        }

        var expected = PolicyNodes.Text(PolicyNodes.Get(entry, "expectBind"));
        if (string.IsNullOrEmpty(expected))
        {
            return SmokeVerdict.Fail($"policy {name}: expectBind must be the address that the surface is declared to bind");
        }

        expected = Normalise(expected);
        var (source, actual, error) = await Read(entry, expected, ct).ConfigureAwait(false);
        var label = $"policy {name} {source}".TrimEnd();
        if (error is not null)
        {
            return SmokeVerdict.Fail($"{label}: {error}");
        }

        return actual == expected
            ? SmokeVerdict.Pass($"{label}: bind={AddressText.Of(actual!)} tls={PolicyNodes.Text(PolicyNodes.Get(entry, "tls"))} remoteHumanAccess={Shown(entry, "remoteHumanAccess")} publicIngress={Shown(entry, "publicIngress")}")
            : SmokeVerdict.Fail($"{label}: bind mismatch, actual={AddressText.Of(actual ?? string.Empty)} expected={AddressText.Of(expected)}");
    }

    // Every surface must say what it is and whether it is TLS-terminated; "scraped machine to machine, no name, no certificate" is a declaration, not an omission.
    private string? Statement(JsonObject entry)
    {
        if (declaration.Services.Violation(entry) is { } violation && violation.StartsWith("type must", StringComparison.Ordinal))
        {
            return violation;
        }

        if (PolicyNodes.Text(PolicyNodes.Get(entry, "tls")) is not { } tls || !declaration.TlsModes.Contains(tls))
        {
            return $"tls must be one of [{string.Join(", ", declaration.TlsModes.Order(StringComparer.Ordinal))}]";
        }

        return !PolicyNodes.Truthy(PolicyNodes.Get(entry, "remoteHumanAccess")) || !PolicyNodes.Truthy(PolicyNodes.Get(entry, "publicIngress"))
            ? "remoteHumanAccess and publicIngress are required"
            : declaration.Services.Violation(entry);
    }

    private async Task<(string Source, string? Actual, string? Error)> Read(JsonObject entry, string expected, CancellationToken ct)
    {
        if (entry.ContainsKey("stack"))
        {
            var stack = PolicyNodes.ComparableText(PolicyNodes.Get(entry, "stack"));
            var key = PolicyNodes.ComparableText(PolicyNodes.Get(entry, "envKey"));
            var source = $"stacks[{stack}].env.{key}";
            return Binds().TryGetValue((stack, key), out var bind) ? (source, Normalise(bind), null) : (source, null, $"no {key} in the {stack} stack env");
        }

        if (entry.ContainsKey("variable"))
        {
            var variable = PolicyNodes.ComparableText(PolicyNodes.Get(entry, "variable"));
            if (!observation.Variables.TryGetPropertyValue(variable, out var value))
            {
                return (variable, null, $"the observation declares no variable {variable}");
            }

            return (variable, SecretNames.Looks(variable) ? "<hidden>" : PolicyNodes.Text(value) is { } text ? Normalise(text) : string.Empty, null);
        }

        if (entry.ContainsKey("file"))
        {
            return await FromFile(entry, expected, ct).ConfigureAwait(false);
        }

        return (string.Empty, null, "entry names no stack, variable or file to read the bind from");
    }

    // No flag means the daemon keeps its own default, which the declaration is then trusted for; adding or changing one without updating the declaration
    // fails here, which is the drift that actually happens.
    private async Task<(string Source, string? Actual, string? Error)> FromFile(JsonObject entry, string expected, CancellationToken ct)
    {
        var file = PolicyNodes.Text(PolicyNodes.Get(entry, "file"));
        var flag = PolicyNodes.Text(PolicyNodes.Get(entry, "listenFlag"));
        if (file is null || !RepositoryPath.IsValid(file) || string.IsNullOrEmpty(flag))
        {
            return (string.Empty, null, "file must be a relative path below the declaration, and listenFlag must name the flag that sets the listen address");
        }

        try
        {
            var text = await EndpointFiles.ReadText(declaration.File.Directory, file, ct).ConfigureAwait(false);
            var argument = PlistArgument().Matches(text).Select(match => match.Groups[1].Value).FirstOrDefault(value => value.StartsWith($"{flag}=", StringComparison.Ordinal));
            return (file, argument is null ? expected : Normalise(argument[(flag.Length + 1)..]), null);
        }
        catch (IOException exception)
        {
            return (file, null, exception.InnerException is FileNotFoundException or DirectoryNotFoundException ? $"no file at {file}" : $"{file} could not be read: {exception.Message}");
        }
    }

    private Dictionary<(string Stack, string Key), string> Binds()
    {
        var binds = new Dictionary<(string, string), string>();
        foreach (var (stack, environment) in observation.Environments)
        {
            foreach (var (key, value) in environment.Where(pair => declaration.BindKeys.Matches(pair.Key)))
            {
                binds[(stack, key)] = PolicyNodes.ComparableText(value);
            }
        }

        return binds;
    }

    // Every published bind must have a policy entry: a port that nobody declared is exactly how undeclared surfaces get onto a host.
    private IEnumerable<SmokeVerdict> Coverage()
    {
        var covered = declaration.Policy
            .Select(pair => pair.Value)
            .OfType<JsonObject>()
            .Where(entry => entry.ContainsKey("stack"))
            .Select(entry => (PolicyNodes.ComparableText(PolicyNodes.Get(entry, "stack")), PolicyNodes.ComparableText(PolicyNodes.Get(entry, "envKey"))))
            .ToHashSet();
        foreach (var ((stack, key), bind) in Binds().OrderBy(pair => pair.Key.Stack, StringComparer.Ordinal).ThenBy(pair => pair.Key.Key, StringComparer.Ordinal))
        {
            var label = $"coverage {stack}:{key}";
            yield return covered.Contains((stack, key))
                ? SmokeVerdict.Pass(label)
                : SmokeVerdict.Fail($"{label}: bind={AddressText.Of(bind)}: published bind has no policy entry");
        }
    }

    private static string Shown(JsonObject entry, string name) => PolicyNodes.Text(PolicyNodes.Get(entry, name)) is { Length: <= 40 } text && text.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-') ? text : "<unstated>";

    [GeneratedRegex("<string>(-[^<]+)</string>")]
    private static partial Regex PlistArgument();
}
