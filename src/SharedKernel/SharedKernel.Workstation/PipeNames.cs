using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>Reads what Windows and the helper write about named pipes. It works on every system.</summary>
internal static class PipeNames
{
    /// <summary>The directory of the named pipes of this host.</summary>
    public const string Directory = @"\\.\pipe\";

    /// <summary>Reports whether one of the paths is that of a pipe. A name can have a <c>\</c>, so the last part alone does not count.</summary>
    public static bool Has(IEnumerable<string> paths, string pipe) => paths.Contains(Directory + pipe, StringComparer.OrdinalIgnoreCase);

    /// <summary>Returns the number of the process in <c>&lt;process&gt;:&lt;thread&gt;</c>, which the helper writes when it starts, or <see langword="null"/>.</summary>
    public static int? RecordedProcess(string text) =>
        text.Trim().Split(':') is [var process, _] && int.TryParse(process, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
}
