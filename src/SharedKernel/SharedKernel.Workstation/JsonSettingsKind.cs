using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation;

/// <summary>JSON settings that get declared members and list entries at any depth, and keep everything else.</summary>
/// <param name="variables">The variables of the source.</param>
internal sealed class JsonSettingsKind(IReadOnlyDictionary<string, string> variables) : IHomeFileKind
{
    /// <inheritdoc />
    public async Task<ReadOnlyMemory<byte>> Render(HomeFileContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var declared = await new SettingsValues(context.Home, variables).Read(context.Source, cancellationToken).ConfigureAwait(false);
        var (set, add) = Document(declared);
        var settings = context.Installed is { } present ? JsonMembers.Object(present, JsonMembers.InstalledFile) : [];
        var original = settings.DeepClone();
        Set(settings, set ?? []);
        Add(settings, add ?? []);
        return context.Installed is { } installed && JsonNode.DeepEquals(original, settings) ? installed : JsonMembers.Indented(settings);
    }

    private static JsonSettingsDocument Document(JsonObject declared)
    {
        try
        {
            return declared.Deserialize(WorkstationJsonContext.Default.JsonSettingsDocument)!;
        }
        catch (JsonException)
        {
            // WHY: The message of the parser can quote the source.
            throw new InvalidOperationException("The source must have only the objects set and add.");
        }
    }

    private static void Set(JsonObject settings, JsonObject declared)
    {
        foreach (var (name, value) in declared)
        {
            if (value is JsonObject members)
            {
                Set(Member<JsonObject>(settings, name, []), members);
            }
            else
            {
                settings[name] = value?.DeepClone();
            }
        }
    }

    private static void Add(JsonObject settings, JsonObject declared)
    {
        foreach (var (name, value) in declared)
        {
            switch (value)
            {
                case JsonObject members:
                    Add(Member<JsonObject>(settings, name, []), members);
                    break;
                case JsonArray entries:
                    Add(Member<JsonArray>(settings, name, []), entries);
                    break;
                default:
                    throw new InvalidOperationException($"The source must have a list or an object for {name} in add.");
            }
        }
    }

    private static void Add(JsonArray list, JsonArray declared)
    {
        foreach (var entry in declared.Where(entry => !list.Any(present => JsonNode.DeepEquals(present, entry))))
        {
            list.Add(entry?.DeepClone());
        }
    }

    /// <summary>Returns the member with the shape that the source needs, which is created when it is missing.</summary>
    /// <exception cref="InvalidOperationException">The user has something else there, so it is not replaced.</exception>
    private static T Member<T>(JsonObject settings, string name, T empty)
        where T : JsonNode
    {
        settings.TryAdd(name, empty);
        return settings[name] as T
            ?? throw new InvalidOperationException($"{JsonMembers.InstalledFile} has another kind of value for {name} than the source. It was not changed.");
    }
}
