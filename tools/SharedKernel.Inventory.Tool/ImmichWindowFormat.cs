using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>The member names of the export reports that the window check reads, because the exporting tool owns that format and the site chooses the tool.</summary>
/// <param name="FileField">The member that holds the path of an exported file.</param>
/// <param name="IdentifierField">The member that holds the identifier of the photograph the file belongs to.</param>
/// <param name="FailureFields">Members whose presence marks a file that failed to export or is missing from the library.</param>
/// <param name="SidecarFlags">Members whose presence marks a row that is metadata written beside a photograph, not an asset of its own.</param>
internal sealed record ImmichWindowFormat(string FileField, string IdentifierField, IReadOnlyList<string> FailureFields, IReadOnlyList<string> SidecarFlags)
{
    /// <summary>Gets the member names of an osxphotos export report.</summary>
    internal static ImmichWindowFormat Default { get; } = new("filename", "uuid", ["error", "missing"], ["sidecar_xmp", "sidecar_json", "sidecar_exiftool", "sidecar_user"]);

    /// <summary>Reads the <c>photos.window</c> section; a missing member keeps its default.</summary>
    /// <exception cref="FormatException">A member name is empty, listed twice or too long.</exception>
    internal static ImmichWindowFormat Read(YamlValue node)
    {
        var fields = Fields(node, [], ["fileField", "identifierField", "failureFields", "sidecarFlags"]);
        var format = new ImmichWindowFormat(
            fields.TryGetValue("fileField", out var file) ? Name(file) : Default.FileField,
            fields.TryGetValue("identifierField", out var identifier) ? Name(identifier) : Default.IdentifierField,
            fields.TryGetValue("failureFields", out var failures) ? Items(failures).Select(Name).ToArray() : Default.FailureFields,
            fields.TryGetValue("sidecarFlags", out var sidecars) ? Items(sidecars).Select(Name).ToArray() : Default.SidecarFlags);
        string[] all = [format.FileField, format.IdentifierField, .. format.FailureFields, .. format.SidecarFlags];
        return all.Distinct(StringComparer.Ordinal).Count() == all.Length && format.FailureFields.Count > 0
            ? format : throw new FormatException("photos.window names a report member twice, or names no failure member.");
    }

    private static string Name(YamlValue value) => Text(value) is { Length: <= 64 } name && name == name.Trim() ? name : throw new FormatException("A report member name is invalid.");
}
