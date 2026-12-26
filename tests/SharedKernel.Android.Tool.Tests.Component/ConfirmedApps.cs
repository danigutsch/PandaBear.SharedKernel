using System.Text.Json.Nodes;

namespace SharedKernel.Android.Tool.Tests.Component;

/// <summary>The records that Obtainium keeps after a person confirmed a link.</summary>
internal static class ConfirmedApps
{
    private const string Discovery = "obtainium://add/";

    /// <summary>Returns the record for a link.</summary>
    public static string For(string link)
    {
        var content = Uri.UnescapeDataString(link["obtainium://".Length..].Split('/', 2)[1]);
        return link.StartsWith(Discovery, StringComparison.Ordinal)
            ? new JsonObject { ["id"] = "org.example.new", ["url"] = content }.ToJsonString()
            : JsonNode.Parse(content)![0]!.ToJsonString();
    }
}
