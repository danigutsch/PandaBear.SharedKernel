using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation;

/// <summary>
/// Reads the declared settings of an agent. Each text can name variables, and an entry of a list can be an object with one member that starts
/// with <c>$</c>, which stands for the paths or the host that this computer has.
/// </summary>
/// <param name="context">The settings file and its source, a JSON object.</param>
/// <param name="host">What the source can take from the host.</param>
internal sealed class SettingsValues(HomeFileContext context, SettingsHost host)
{
    private const string Existing = "$existing";
    private const string Host = "$host";
    private const string Repositories = "$repositories";

    private static readonly string[] Reserved = [Existing, Host, Repositories];

    /// <summary>Returns the settings with every variable replaced and every such entry resolved.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <exception cref="InvalidOperationException">The source is invalid, or a file that names a host must not be used.</exception>
    /// <exception cref="IOException">A directory or a file cannot be read.</exception>
    public async Task<JsonObject> Read(CancellationToken cancellationToken) =>
        await Members(JsonMembers.Object(context.Source, "The source"), cancellationToken).ConfigureAwait(false);

    private async Task<JsonObject> Members(JsonObject declared, CancellationToken cancellationToken)
    {
        JsonObject resolved = [];
        foreach (var (name, value) in declared)
        {
            if (Array.Find(Reserved, reserved => name.AsSpan().Trim().Equals(reserved, StringComparison.OrdinalIgnoreCase)) is { } entry)
            {
                throw new InvalidOperationException($"The source can have {entry} only as the one member of an object in a list.");
            }

            resolved[name] = await Value(value, cancellationToken).ConfigureAwait(false);
        }

        return resolved;
    }

    private async Task<JsonNode?> Value(JsonNode? declared, CancellationToken cancellationToken)
    {
        switch (declared)
        {
            case JsonObject members:
                return await Members(members, cancellationToken).ConfigureAwait(false);
            case JsonArray entries:
                JsonArray resolved = [];
                foreach (var entry in entries)
                {
                    if (NeedsMissingDirectory(entry))
                    {
                        host.Note($"{context.File.Target}: entries of lists that use the variable {TemplateText.RuntimeDirectory} were left out, because Windows has no runtime directory.");
                        continue;
                    }

                    foreach (var value in await Entry(entry, cancellationToken).ConfigureAwait(false))
                    {
                        resolved.Add(value);
                    }
                }

                return resolved;
            case JsonValue text when text.GetValueKind() == JsonValueKind.String:
                return TemplateText.Render(text.GetValue<string>(), host.Variables);
            default:
                return declared?.DeepClone();
        }
    }

    private async Task<IEnumerable<JsonNode?>> Entry(JsonNode? declared, CancellationToken cancellationToken)
    {
        if (declared is not JsonObject { Count: 1 } members || members.First() is not { Key: ['$', ..] name } member)
        {
            return [await Value(declared, cancellationToken).ConfigureAwait(false)];
        }

        KeyValuePair<string, JsonNode?> entry = new(name, await Value(member.Value, cancellationToken).ConfigureAwait(false));

        IEnumerable<string> found = entry.Key switch
        {
            // WHY: The entry is written in the form of the host, as a repository of a search is, so both kinds of entry match the same paths.
            Existing => Path.GetFullPath(AbsolutePath(entry)) is var path && Path.Exists(path) ? [path] : [],
            Host => await AgentName(Text(entry), cancellationToken).ConfigureAwait(false) is { } agentHost ? [agentHost] : [],
            Repositories => Search(entry.Value).Find(context.Home),
            _ => throw new InvalidOperationException($"The source has an entry with an unknown name. The names are {Existing}, {Host}, and {Repositories}."),
        };
        return found.Select(static text => (JsonNode?)text);
    }

    /// <summary>Returns the host that a file names. When private files are declared, only one of them as the last delivery left it can name a host.</summary>
    private async Task<string?> AgentName(string file, CancellationToken cancellationToken)
    {
        var isDelivery = host.PrivateFiles is null || host.PrivateFiles.Files.Any(delivered => delivered.Target == file && delivered.Format == PrivateFile.Raw);
        var installed = isDelivery ? await AgentHost.Read(context.Home, file, cancellationToken).ConfigureAwait(false) : null;
        if (host.PrivateFiles is not { } files)
        {
            return AgentHost.TryName(installed, out var name) ? name : throw new InvalidOperationException($"{file} must hold {AgentHost.Form}.");
        }

        if (installed is null || !await PrivateFilesStep.IsUnchanged(files, context.Home, file, installed, cancellationToken).ConfigureAwait(false))
        {
            host.Note($"{context.File.Target}: the entry of {Host} for {file} was left out, because it is no raw file of privateFiles that the receipt lists as delivered and unchanged.");
            return null;
        }

        if (AgentHost.TryName(installed, out var delivered))
        {
            return delivered;
        }

        host.Note($"{context.File.Target}: the entry of {Host} for {file} was left out, because the file does not hold {AgentHost.Form}.");
        return null;
    }

    // WHY: An entry that is left out also leaves the installed list, which can be a denial. Only Windows never has the directory, so only there
    // no earlier run can have written the entry.
    private static bool NeedsMissingDirectory(JsonNode? entry) =>
        OperatingSystem.IsWindows()
        && entry?.ToJsonString().Contains("{{" + TemplateText.RuntimeDirectory + "}}", StringComparison.Ordinal) == true;

    private static string Text(KeyValuePair<string, JsonNode?> entry) => entry.Value is JsonValue value && value.TryGetValue<string>(out var text)
        ? text
        : throw new InvalidOperationException($"The source must have a text for {entry.Key}.");

    private static string AbsolutePath(KeyValuePair<string, JsonNode?> entry) => Text(entry) is var path && Path.IsPathFullyQualified(path)
        ? path
        : throw new InvalidOperationException($$$"""The source must have an absolute path for {{{entry.Key}}}, such as {{home}}/.example.""");

    private static RepositorySearch Search(JsonNode? declared)
    {
        try
        {
            if (declared?.Deserialize(WorkstationJsonContext.Default.RepositorySearch) is { IsValid: true } search)
            {
                return search;
            }
        }
        catch (JsonException)
        {
            // WHY: The message of the parser can quote the source.
        }

        throw new InvalidOperationException(
            $"The source must have an object for {Repositories} with the path below, and optionally depth from 1 to {RepositorySearch.MaxDepth}, except, entries, and existing. Each path must stay below its directory.");
    }
}
