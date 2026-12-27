using SharedKernel.IO;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reads the listener pin of a host-networked app out of the file that applies it. Host networking binds the host's interfaces directly, so an
/// address that the declaration publishes is never applied and a check of it would be a green result over an unpinned listener. The pin is read, not trusted.
/// </summary>
/// <param name="directory">The directory of the declaration, under which the pin file is read.</param>
internal sealed class AppPinCheck(string directory)
{
    private static readonly string[] Wildcards = ["[::]", "::", "0.0.0.0", "*"];

    /// <summary>Checks the <c>pinnedBy</c> mapping of a policy entry.</summary>
    /// <remarks>Two mechanisms, because not every image offers both: <c>env</c> names an environment variable, <c>arg</c> a command-line flag. An image whose
    /// listener has no environment variable is answered by its flag, because an environment variable that the container never reads proves nothing.</remarks>
    public async Task<PinResult> Check(JsonNode? pinnedBy, string app, CancellationToken ct)
    {
        if (pinnedBy is not JsonObject pin)
        {
            return PinResult.Fail("pinnedBy must be a mapping of file, env or arg, expected");
        }

        var file = PolicyNodes.Text(PolicyNodes.Get(pin, "file"));
        var env = PolicyNodes.Truthy(PolicyNodes.Get(pin, "env")) ? PolicyNodes.Text(PolicyNodes.Get(pin, "env")) : null;
        var arg = PolicyNodes.Truthy(PolicyNodes.Get(pin, "arg")) ? PolicyNodes.Text(PolicyNodes.Get(pin, "arg")) : null;
        if (file is null || (env is null && arg is null))
        {
            return PinResult.Fail("pinnedBy needs file and one of env or arg");
        }

        if (env is not null && arg is not null)
        {
            return PinResult.Fail($"{app}: pinnedBy names both env and arg; one of them is not the pin");
        }

        var expected = PolicyNodes.Text(PolicyNodes.Get(pin, "expected"));
        if (string.IsNullOrWhiteSpace(expected))
        {
            return PinResult.Fail($"{app}: expected is empty, which the app reads as every address");
        }

        if (Wildcards.FirstOrDefault(wildcard => expected.Contains(wildcard, StringComparison.Ordinal)) is not null)
        {
            return PinResult.Fail($"{app}: expected {PolicyNodes.Brief(JsonValue.Create(expected))} is a wildcard, not a pin");
        }

        var (document, error) = await Read(file, app, ct).ConfigureAwait(false);
        return error is not null ? PinResult.Fail(error) : env is null ? FromFlag(document!, file, app, arg!, expected) : FromEnvironment(document!, file, app, env, expected);
    }

    private static PinResult FromFlag(JsonObject document, string file, string app, string flag, string expected)
    {
        var found = Services(document)
            .SelectMany(service => PolicyNodes.Get(service, "command") is JsonArray command ? command : [])
            .Select(PolicyNodes.ComparableText)
            .Where(text => text.StartsWith($"{flag}=", StringComparison.Ordinal))
            .Select(text => text[(flag.Length + 1)..])
            .ToArray();
        if (found.Length == 0)
        {
            return PinResult.Fail($"{app}: {file} passes no {flag} argument");
        }

        var hidden = SecretNames.Looks(flag);
        var unpinned = found.Where(value => value != expected).ToArray();
        return unpinned.Length > 0
            ? new($"{app}: {file} passes {flag} {(hidden ? "a value that is not shown" : "[" + string.Join(", ", unpinned.Select(AddressText.Of)) + "]")}, declared {PolicyNodes.Brief(JsonValue.Create(expected))}", hidden ? null : AddressText.Of(found[^1]))
            : new(null, hidden ? null : AddressText.Of(found[^1]));
    }

    private static PinResult FromEnvironment(JsonObject document, string file, string app, string variable, string expected)
    {
        JsonNode? actual = null;
        var present = false;
        foreach (var service in Services(document))
        {
            if (PolicyNodes.Get(service, "environment") is JsonObject environment && environment.TryGetPropertyValue(variable, out var value))
            {
                actual = value;
                present = true;
            }
        }

        if (!present)
        {
            return PinResult.Fail($"{app}: {file} does not set {variable}");
        }

        var text = PolicyNodes.ComparableText(actual);
        var hidden = SecretNames.Looks(variable);
        return text == expected
            ? new(null, hidden ? null : AddressText.Of(text))
            : new($"{app}: {variable} is {(hidden ? "a value that is not shown" : AddressText.Of(text))}, declared {PolicyNodes.Brief(JsonValue.Create(expected))}", hidden ? null : AddressText.Of(text));
    }

    private static IEnumerable<JsonObject> Services(JsonObject document)
        => PolicyNodes.Get(document, "services") is JsonObject services ? services.Select(pair => pair.Value).OfType<JsonObject>() : [];

    private async Task<(JsonObject? Document, string? Error)> Read(string file, string app, CancellationToken ct)
    {
        if (!RepositoryPath.IsValid(file))
        {
            return (null, $"{app}: pinnedBy names a file that is not a relative path below the declaration");
        }

        try
        {
            var text = await EndpointFiles.ReadText(directory, file, ct).ConfigureAwait(false);
            var node = string.IsNullOrWhiteSpace(text) ? new JsonObject() : PolicyNodes.FromYaml(text);
            return node is not null and not JsonObject
                ? (null, $"{app}: {file} is not a mapping")
                : (node as JsonObject ?? new JsonObject(), null);
        }
        catch (IOException exception)
        {
            return (null, exception.InnerException is FileNotFoundException or DirectoryNotFoundException ? $"{app}: pinnedBy names {file}, which does not exist" : $"{app}: {file} could not be read: {exception.Message}");
        }
        catch (FormatException)
        {
            return (null, $"{app}: {file} is not valid YAML");
        }
    }
}
