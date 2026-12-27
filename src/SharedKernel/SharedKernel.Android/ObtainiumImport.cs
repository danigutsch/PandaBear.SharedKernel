using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.Android;

/// <summary>
/// The apps that a declaration wants in Obtainium, merged with what the phone already knows about them. An app that the phone does not know yet has no
/// package name, so it becomes a link with which Obtainium finds it.
/// </summary>
public sealed class ObtainiumImport
{
    /// <summary>The largest input and the largest rendered file: 16 MiB.</summary>
    public const int MaxBytes = 16 * 1024 * 1024;

    private static readonly string[] Preferences = ["pinned", "categories", "disabled"];

    private readonly JsonArray _apps;
    private readonly IReadOnlyList<string> _undiscovered;

    private ObtainiumImport(JsonArray apps, IReadOnlyList<string> undiscovered)
    {
        _apps = apps;
        _undiscovered = undiscovered;
    }

    /// <summary>Gets the number of declared apps that the phone does not know yet.</summary>
    public int UndiscoveredCount => _undiscovered.Count;

    /// <summary>Merges a declaration with an export.</summary>
    /// <param name="declaration">JSON with <c>version</c> 1 and <c>apps</c>, each with <c>name</c>, <c>source</c> and optional <c>obtainium</c> settings.</param>
    /// <param name="export">The export of a phone, without the settings of the app itself.</param>
    /// <returns>The merged apps in the order of the declaration.</returns>
    /// <exception cref="InvalidOperationException">An input is invalid. The message names the position of an entry and no value.</exception>
    public static ObtainiumImport Create(ReadOnlySpan<byte> declaration, ReadOnlySpan<byte> export)
    {
        const string declarationName = "The app declaration";
        const string exportName = "The export";
        var declared = StrictJson.ParseObject(declaration, declarationName);
        var observed = StrictJson.ParseObject(export, exportName);
        if (StrictJson.Number(declared, "version") != 1 || declared["apps"] is not JsonArray declaredApps)
        {
            throw new InvalidOperationException($"{declarationName} needs version 1 and apps.");
        }

        if (observed["apps"] is not JsonArray observedApps || observed["settings"] is not (null or JsonObject { Count: 0 }))
        {
            throw new InvalidOperationException($"{exportName} needs apps, and no settings of the app itself.");
        }

        var known = Known(observedApps);
        HashSet<string> sources = new(StringComparer.Ordinal);
        JsonArray apps = [];
        List<string> undiscovered = [];
        for (var index = 0; index < declaredApps.Count; index++)
        {
            var description = Entry("Declared app", index);
            var app = declaredApps[index] as JsonObject ?? throw new InvalidOperationException($"{description} must be an object.");
            var name = StrictJson.RequiredText(app, "name", description);
            var url = StrictJson.RequiredText(app, "source", description);
            var source = SourceUrl.Normalize(url, description);
            if (!sources.Add(source))
            {
                throw new InvalidOperationException($"{description}: the source is declared twice.");
            }

            var managed = ManagedAppSettings.Read(app, description);
            if (known.TryGetValue(source, out var phone))
            {
                apps.Add((JsonNode)Merge(name, url, phone, managed));
            }
            else
            {
                undiscovered.Add(url);
            }
        }

        return new ObtainiumImport(apps, undiscovered);
    }

    /// <summary>Renders the file that Obtainium imports. It holds only the apps that the phone knows.</summary>
    /// <exception cref="InvalidOperationException">The file is larger than <see cref="MaxBytes"/>.</exception>
    public byte[] ToImportFile() => Render(new JsonObject { ["apps"] = _apps.DeepClone() });

    /// <summary>Renders the list of links that Obtainium opens: one for each unknown app first, then the known apps in batches.</summary>
    /// <param name="linkLimit">The longest link, in characters. A batch splits only between two apps.</param>
    /// <exception cref="InvalidOperationException">One app alone is longer than the limit, or the file is larger than <see cref="MaxBytes"/>.</exception>
    public byte[] ToLinkFile(int linkLimit) => Render(new JsonObject
    {
        ["version"] = 1,
        ["links"] = new JsonArray([.. ObtainiumLinks.Create(_apps, _undiscovered, linkLimit).Select(static link => (JsonNode?)link)]),
    });

    private static Dictionary<string, JsonObject> Known(JsonArray apps)
    {
        Dictionary<string, JsonObject> known = new(StringComparer.Ordinal);
        HashSet<string> ids = new(StringComparer.Ordinal);
        for (var index = 0; index < apps.Count; index++)
        {
            var description = Entry("Exported app", index);
            var app = apps[index] as JsonObject ?? throw new InvalidOperationException($"{description} must be an object.");
            if (!known.TryAdd(SourceUrl.Normalize(StrictJson.RequiredText(app, "url", description), description), app)
                || !ids.Add(StrictJson.RequiredText(app, "id", description)))
            {
                throw new InvalidOperationException($"{description}: the source or the id is used twice.");
            }
        }

        return known;
    }

    private static JsonObject Merge(string name, string url, JsonObject phone, JsonObject managed)
    {
        const string description = "The stored settings of an exported app";
        var stored = StrictJson.Text(phone, "additionalSettings");
        var settings = string.IsNullOrEmpty(stored)
            ? []
            : StrictJson.Parse(stored, description) as JsonObject ?? throw new InvalidOperationException($"{description} must be a JSON object.");
        JsonObject record = new()
        {
            ["id"] = phone["id"]!.DeepClone(),
            ["author"] = StrictJson.Text(phone, "author") ?? throw new InvalidOperationException("An exported app has no author."),
            ["name"] = name,
            ["url"] = url,
            ["preferredApkIndex"] = phone["preferredApkIndex"]?.DeepClone() ?? 0,
        };
        foreach (var preference in Preferences)
        {
            if (phone.TryGetPropertyValue(preference, out var value))
            {
                record[preference] = value?.DeepClone();
            }
        }

        foreach (var (setting, value) in managed)
        {
            var target = setting is "allowIdChange" or "overrideSource" ? record : settings;
            target[setting] = value?.DeepClone();
        }

        record["additionalSettings"] = settings.ToJsonString();
        return record;
    }

    private static byte[] Render(JsonObject document)
    {
        var content = StrictJson.Write(writer => document.WriteTo(writer));
        return content.Length <= MaxBytes ? content : throw new InvalidOperationException("The rendered file is larger than 16 MiB.");
    }

    private static string Entry(string kind, int index) => string.Create(CultureInfo.InvariantCulture, $"{kind} {index + 1}");
}
