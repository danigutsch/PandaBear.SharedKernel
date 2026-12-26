using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Merges settings of Windows Terminal as text.</summary>
internal static class TerminalScenario
{
    private static readonly JsonDocumentOptions Commented = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    /// <summary>Returns the installed settings with the declared ones.</summary>
    public static string Merge(string? installed, string source)
    {
        // WHY: A plain null would become an empty memory through the conversion from an array.
        var present = installed is null ? default(ReadOnlyMemory<byte>?) : Encoding.UTF8.GetBytes(installed);
        return Encoding.UTF8.GetString(TerminalSettings.Merge(present, Encoding.UTF8.GetBytes(source)).Span);
    }

    /// <summary>Checks the values, without the order of the members and the text around them.</summary>
    public static void ShouldHold(this string merged, string expected) =>
        JsonNode.DeepEquals(JsonNode.Parse(merged, documentOptions: Commented), JsonNode.Parse(expected)).ShouldBeTrue(merged);
}
