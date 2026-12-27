using System.Globalization;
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

    private const int MaxShown = 5;

    private readonly List<(string[] List, string File, string Reason, string Remedy)> _undecided = [];
    private readonly List<(string[] List, string File)> _withdrawn = [];

    /// <summary>Returns the settings with every variable replaced and every such entry resolved.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <exception cref="InvalidOperationException">The source is invalid, or a file that names a host must not be used.</exception>
    /// <exception cref="IOException">A directory or a file cannot be read.</exception>
    public async Task<JsonObject> Read(CancellationToken cancellationToken) =>
        await Members(JsonMembers.Object(context.Source, "The source"), [], false, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Refuses the settings when an installed list would lose an entry while nothing decides the host of an entry of the source, because the lost
    /// one can be that host. Without a loss, such an entry is only a note. A loss after a host was withdrawn is a note too.
    /// </summary>
    /// <param name="lost">
    /// Returns the entries that an installed list would lose, by the path of the list. An entry that is no text is <see langword="null"/>, because it can
    /// hold a secret beside the host.
    /// </param>
    /// <param name="skipped">How many of the first names of a path the installed file does not have.</param>
    /// <exception cref="InvalidOperationException">An installed list would lose an entry.</exception>
    public void RequireDecided(Func<string[], IEnumerable<string?>> lost, int skipped = 0)
    {
        foreach (var (list, file, reason, remedy) in _undecided)
        {
            var path = list[skipped..];
            if (Shown(lost(path)) is { } entries)
            {
                throw new InvalidOperationException($"The list {string.Join('.', path)} would lose {entries}, because nothing decides the entry of {Host} for {file}: {reason}. {remedy}");
            }
        }

        foreach (var (_, file, reason, _) in _undecided)
        {
            host.Note($"{context.File.Target}: the entry of {Host} for {file} was left out, because {reason}.");
        }

        foreach (var (list, file) in _withdrawn)
        {
            var path = list[skipped..];
            if (Shown(lost(path)) is { } entries)
            {
                host.Removal($"{context.File.Target}: the list {string.Join('.', path)} loses {entries}, because {file} names no host.");
            }
        }
    }

    /// <summary>Returns the first texts and the number of the other entries, or <see langword="null"/> without an entry.</summary>
    private static string? Shown(IEnumerable<string?> entries)
    {
        var all = entries.ToArray();
        string[] texts = [.. all.OfType<string>()];
        var others = all.Length - texts.Length;
        string[] parts =
        [
            .. texts.Take(MaxShown).Select(UntrustedText.Shown),
            .. texts.Length > MaxShown ? [string.Create(CultureInfo.InvariantCulture, $"{texts.Length - MaxShown} more")] : Array.Empty<string>(),
            .. others switch
            {
                0 => Array.Empty<string>(),
                1 => ["1 entry that is no text"],
                _ => [string.Create(CultureInfo.InvariantCulture, $"{others} entries that are no text")],
            },
        ];
        return parts.Length == 0 ? null : string.Join(", ", parts);
    }

    /// <summary>Resolves an object.</summary>
    /// <param name="declared">The object.</param>
    /// <param name="path">The names that lead to it, or to the outermost list around it.</param>
    /// <param name="isInList">Whether a list is around it, which is replaced as a whole.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    private async Task<JsonObject> Members(JsonObject declared, string[] path, bool isInList, CancellationToken cancellationToken)
    {
        JsonObject resolved = [];
        foreach (var (name, value) in declared)
        {
            if (Array.Find(Reserved, reserved => name.AsSpan().Trim().Equals(reserved, StringComparison.OrdinalIgnoreCase)) is { } entry)
            {
                throw new InvalidOperationException($"The source can have {entry} only as the one member of an object in a list.");
            }

            resolved[name] = await Value(value, isInList ? path : [.. path, name], isInList, cancellationToken).ConfigureAwait(false);
        }

        return resolved;
    }

    private async Task<JsonNode?> Value(JsonNode? declared, string[] path, bool isInList, CancellationToken cancellationToken)
    {
        switch (declared)
        {
            case JsonObject members:
                return await Members(members, path, isInList, cancellationToken).ConfigureAwait(false);
            case JsonArray entries:
                JsonArray resolved = [];
                foreach (var entry in entries)
                {
                    if (NeedsMissingDirectory(entry))
                    {
                        host.Note($"{context.File.Target}: entries of lists that use the variable {TemplateText.RuntimeDirectory} were left out, because Windows has no runtime directory.");
                        continue;
                    }

                    foreach (var value in await Entry(entry, path, cancellationToken).ConfigureAwait(false))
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

    private async Task<IEnumerable<JsonNode?>> Entry(JsonNode? declared, string[] list, CancellationToken cancellationToken)
    {
        if (declared is not JsonObject { Count: 1 } members || members.First() is not { Key: ['$', ..] name } member)
        {
            return [await Value(declared, list, true, cancellationToken).ConfigureAwait(false)];
        }

        KeyValuePair<string, JsonNode?> entry = new(name, await Value(member.Value, list, true, cancellationToken).ConfigureAwait(false));

        IEnumerable<string> found = entry.Key switch
        {
            // WHY: The entry is written in the form of the host, as a repository of a search is, so both kinds of entry match the same paths.
            Existing => Path.GetFullPath(AbsolutePath(entry)) is var path && Path.Exists(path) ? [path] : [],
            Host => await AgentName(Text(entry), list, cancellationToken).ConfigureAwait(false) is { } agentHost ? [agentHost] : [],
            Repositories => Search(entry.Value).Find(context.Home),
            _ => throw new InvalidOperationException($"The source has an entry with an unknown name. The names are {Existing}, {Host}, and {Repositories}."),
        };
        return found.Select(static text => (JsonNode?)text);
    }

    /// <summary>Returns the host that a file names. When private files are declared, only one of them as the last delivery left it can name a host.</summary>
    private async Task<string?> AgentName(string file, string[] list, CancellationToken cancellationToken)
    {
        var isDelivery = host.PrivateFiles is null || host.PrivateFiles.Files.Any(delivered => delivered.Target == file && delivered.Format == PrivateFile.Raw);
        var installed = isDelivery ? await AgentHost.Read(context.Home, file, cancellationToken).ConfigureAwait(false) : null;
        if (host.PrivateFiles is { } files
            && (installed is null || !await PrivateFilesStep.IsUnchanged(files, context.Home, file, installed, cancellationToken).ConfigureAwait(false)))
        {
            _undecided.Add((
                list, file, "it is no raw file of privateFiles that the receipt lists as delivered and unchanged",
                "Deliver it with converge, or with private-files apply and a revision."));
            return null;
        }

        if (installed is null)
        {
            _undecided.Add((list, file, "the file is missing", "Write the host into it, or leave it empty to remove the host."));
            return null;
        }

        if (AgentHost.TryName(installed, out var name))
        {
            if (name is null)
            {
                _withdrawn.Add((list, file));
            }

            return name;
        }

        if (host.PrivateFiles is null)
        {
            throw new InvalidOperationException($"{file} must hold {AgentHost.Form}.");
        }

        _undecided.Add((list, file, $"the file does not hold {AgentHost.Form}", "Deliver such a name."));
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
