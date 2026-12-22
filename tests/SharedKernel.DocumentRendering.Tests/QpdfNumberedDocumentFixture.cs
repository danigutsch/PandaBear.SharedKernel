using System.Text.Json.Nodes;

namespace SharedKernel.DocumentRendering.Tests;

/// <summary>Builds qpdf reply variations for the numbered normalization tests.</summary>
internal static class QpdfNumberedDocumentFixture
{
    /// <summary>Applies a targeted edit to an independent copy of a fixture reply.</summary>
    public static string Edit(string json, Action<JsonObject> edit)
    {
        var result = JsonNode.Parse(json)!.AsObject();
        edit(result);
        return result.ToJsonString();
    }

    /// <summary>Gets the first page dictionary in the fixture's selected-object reply.</summary>
    public static JsonObject SelectedPage(JsonObject metadata) =>
        metadata["qpdf"]![1]!["obj:5 0 R"]!["value"]!.AsObject();
}
