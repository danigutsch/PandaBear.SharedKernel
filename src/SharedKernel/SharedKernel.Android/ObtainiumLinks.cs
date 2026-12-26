using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Android;

/// <summary>Writes and reads the links that open Obtainium.</summary>
internal static class ObtainiumLinks
{
    private const string DiscoveryPrefix = "obtainium://add/";
    private const string AppsPrefix = "obtainium://apps/";
    private const string BatchStart = AppsPrefix + "%5B";
    private const string BatchEnd = "%5D";
    private const string Separator = "%2C";

    /// <summary>Creates one link for each unknown source, then as few links as the limit allows for the known apps.</summary>
    /// <exception cref="InvalidOperationException">One link alone is longer than <paramref name="limit"/>.</exception>
    public static IReadOnlyList<string> Create(JsonArray apps, IReadOnlyList<string> undiscovered, int limit)
    {
        List<string> links = [];
        foreach (var source in undiscovered)
        {
            links.Add(Checked(DiscoveryPrefix + Uri.EscapeDataString(source), limit));
        }

        StringBuilder batch = new(BatchStart);
        foreach (var app in apps)
        {
            var encoded = Uri.EscapeDataString(app!.ToJsonString());
            _ = Checked(BatchStart + encoded + BatchEnd, limit);
            if (batch.Length > BatchStart.Length && batch.Length + Separator.Length + encoded.Length + BatchEnd.Length > limit)
            {
                links.Add(batch.Append(BatchEnd).ToString());
                batch.Clear().Append(BatchStart);
            }

            batch.Append(batch.Length > BatchStart.Length ? Separator : string.Empty).Append(encoded);
        }

        if (batch.Length > BatchStart.Length)
        {
            links.Add(batch.Append(BatchEnd).ToString());
        }

        return links;
    }

    /// <summary>Reads the links of a rendered file.</summary>
    /// <exception cref="InvalidOperationException">The file is not a link list, or a link has another form.</exception>
    public static IReadOnlyList<ObtainiumLink> Read(ReadOnlySpan<byte> content)
    {
        const string description = "The link file";
        return StrictJson.ParseObject(content, description)["links"] is JsonArray links
            ? [.. links.Select(static link => Parse(link is JsonValue value && value.TryGetValue<string>(out var text) ? text : string.Empty))]
            : throw new InvalidOperationException($"{description} has no links.");
    }

    private static ObtainiumLink Parse(string link)
    {
        const string description = "A link";
        if (link.StartsWith(DiscoveryPrefix, StringComparison.Ordinal) && !link.Any(char.IsControl))
        {
            return new ObtainiumLink(link, SourceUrl.Normalize(Uri.UnescapeDataString(link[DiscoveryPrefix.Length..]), description), []);
        }

        return link.StartsWith(AppsPrefix, StringComparison.Ordinal) && !link.Any(char.IsControl)
            && StrictJson.Parse(Uri.UnescapeDataString(link[AppsPrefix.Length..]), description) is JsonArray apps && apps.All(static app => app is JsonObject)
                ? new ObtainiumLink(link, Source: null, [.. apps.Select(static app => app!.AsObject())])
                : throw new InvalidOperationException("The link file holds a link that this version does not know.");
    }

    private static string Checked(string link, int limit) =>
        link.Length <= limit ? link : throw new InvalidOperationException("One app is longer than the link limit. Import a file instead, or raise linkLimit.");
}
