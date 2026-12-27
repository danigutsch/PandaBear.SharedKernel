using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Android;

/// <summary>The apps that Obtainium tracks on a phone, read from the files that the app keeps for them.</summary>
public sealed class ObtainiumMirror
{
    private const int MaxBytes = 16 * 1024 * 1024;

    // WHY: A link in place of a file could point the capture at another app's data, so it stops the read.
    private const string ReadFiles = """
        set -eu
        IFS= read -r directory
        cd "$directory"
        [ -r . ] && [ -x . ] || exit 1
        for file in ./*.json; do
            [ "$file" != './*.json' ] || [ -e "$file" ] || break
            [ ! -L "$file" ] && [ -f "$file" ] || exit 1
            cat "$file"
            printf '\000'
        done
        """;

    private readonly SortedDictionary<string, JsonObject> _apps;

    private ObtainiumMirror(SortedDictionary<string, JsonObject> apps) => _apps = apps;

    /// <summary>Gets a value indicating whether Obtainium tracks no app, as after a new installation.</summary>
    public bool IsEmpty => _apps.Count == 0;

    /// <summary>Gets the number of tracked apps.</summary>
    internal int Count => _apps.Count;

    /// <summary>Reads the files.</summary>
    /// <param name="device">The phone.</param>
    /// <param name="settings">The directory on the phone.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="IOException">The directory cannot be read, or holds something else than regular files with that name.</exception>
    /// <exception cref="InvalidOperationException">A record is incomplete, is not JSON, has no id, or shares its id with another.</exception>
    public static async Task<ObtainiumMirror> Read(AdbDevice device, ObtainiumSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(settings);
        return Parse(await device.Read(ReadFiles, Encoding.UTF8.GetBytes(settings.MirrorDirectory + "\n"), MaxBytes, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Renders an export with the apps sorted by id and without the settings of Obtainium itself, which can hold access tokens.</summary>
    /// <param name="schemaVersion">The <c>schemaVersion</c> of the export.</param>
    /// <param name="observed">When the phone was read, or <see langword="null"/> to compare two snapshots.</param>
    /// <returns>The export as UTF-8 JSON.</returns>
    public byte[] ToSnapshot(int schemaVersion, DateTimeOffset? observed) => StrictJson.Write(writer =>
    {
        writer.WriteStartObject();
        writer.WriteString("appVersion", "0.0.0");
        writer.WriteStartArray("apps");
        foreach (var app in _apps.Values)
        {
            using var document = JsonDocument.Parse(app.ToJsonString());
            AppExport.WriteSorted(document.RootElement, writer, []);
        }

        writer.WriteEndArray();
        if (observed is { } time)
        {
            writer.WriteString("exportedAt", time);
        }

        writer.WriteNumber("schemaVersion", schemaVersion);
        writer.WriteNull("settings");
        writer.WriteEndObject();
    });

    /// <summary>Parses records that each end with a null character.</summary>
    /// <exception cref="InvalidOperationException">A record is incomplete, is not JSON, has no id, or shares its id with another.</exception>
    internal static ObtainiumMirror Parse(string records)
    {
        SortedDictionary<string, JsonObject> apps = new(StringComparer.Ordinal);
        if (records.Length > 0 && records[^1] != '\0')
        {
            throw new InvalidOperationException("The phone sent an incomplete list of Obtainium apps.");
        }

        foreach (var record in records.Split('\0')[..^1])
        {
            const string description = "An Obtainium app of the phone";
            var app = StrictJson.Parse(record, description) as JsonObject ?? throw new InvalidOperationException($"{description} is not a JSON object.");
            if (!apps.TryAdd(StrictJson.RequiredText(app, "id", description), app))
            {
                throw new InvalidOperationException($"{description} shares its id with another one.");
            }
        }

        return new ObtainiumMirror(apps);
    }

    /// <summary>Reports whether the phone already shows what <paramref name="link"/> asks for.</summary>
    internal bool Shows(ObtainiumLink link) => link.Source is { } source
        ? _apps.Values.Any(app => SourceUrl.TryNormalize(StrictJson.Text(app, "url"), out var url) && url == source)
        : link.Apps.All(app => StrictJson.Text(app, "id") is { } id && _apps.TryGetValue(id, out var phone) && Covers(phone, app));

    /// <summary>Reports whether every member of <paramref name="expected"/> has the same value on the phone. The phone may have more members.</summary>
    private static bool Covers(JsonObject phone, JsonObject expected) => expected.All(member =>
        phone.TryGetPropertyValue(member.Key, out var actual)
        && (member.Key == "additionalSettings"
            ? Settings(expected).All(setting => Settings(phone).TryGetPropertyValue(setting.Key, out var value) && JsonNode.DeepEquals(setting.Value, value))
            : JsonNode.DeepEquals(member.Value, actual)));

    private static JsonObject Settings(JsonObject app) =>
        StrictJson.Text(app, "additionalSettings") is { Length: > 0 } text && StrictJson.Parse(text, "The stored settings of an app") is JsonObject settings ? settings : [];
}
