using System.Globalization;

namespace SharedKernel.Android;

/// <summary>The JSON shape of <c>.config/sharedkernel-android.json</c>.</summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="Adb">Where a phone may be reached.</param>
/// <param name="Packages">The packages that stay.</param>
/// <param name="Obtainium">The Obtainium app.</param>
/// <param name="Releases">The release check.</param>
/// <param name="Captures">The app exports to capture.</param>
internal sealed record PhoneDocument(
    int Version,
    AdbSettings? Adb = null,
    PackageSettings? Packages = null,
    ObtainiumSettings? Obtainium = null,
    ReleaseSettings? Releases = null,
    IReadOnlyList<CaptureSettings>? Captures = null)
{
    /// <summary>Gets the first problem of the document, which starts with a JSON path, or <see langword="null"/>.</summary>
    public string? Problem => this switch
    {
        { Version: not 1 } => "version must be 1.",
        { Adb.Problem: { } adb } => "adb." + adb,
        { Packages.Problem: { } packages } => "packages." + packages,
        { Obtainium.Problem: { } obtainium } => "obtainium." + obtainium,
        { Releases.Problem: { } releases } => "releases." + releases,
        _ => CapturesProblem(),
    };

    private string? CapturesProblem()
    {
        HashSet<string> names = new(StringComparer.Ordinal);
        for (var index = 0; index < (Captures?.Count ?? 0); index++)
        {
            // WHY: JSON can hold null entries in spite of the type.
            var problem = (CaptureSettings?)Captures![index] is { } capture
                ? capture.Problem ?? (names.Add(capture.Name) ? null : "name is used more than once.")
                : "value must be an object.";
            if (problem is not null)
            {
                return string.Create(CultureInfo.InvariantCulture, $"captures[{index}].{problem}");
            }
        }

        return null;
    }
}
