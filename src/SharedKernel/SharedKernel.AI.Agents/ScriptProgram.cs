namespace SharedKernel.AI.Agents;

/// <summary>
/// Finds the program that runs a script. Many skills are written for <c>bash scripts/name.sh</c>, and some systems keep no permission to
/// execute, so a script is never started by itself when its program is known.
/// </summary>
internal static class ScriptProgram
{
    private const string Marker = "#!";

    // Linux reads no more than this either.
    private const int MaxFirstLine = 256;

    /// <summary>Returns the program and its argument, or nothing when only the script itself can tell.</summary>
    /// <param name="script">The path of the script.</param>
    public static string[] Find(string script)
    {
        // WHY: Like Linux does it: one program, and all the rest of the line is one argument.
        var parts = FirstLine(script) is var line && line.StartsWith(Marker, StringComparison.Ordinal)
            ? line[Marker.Length..].Trim().Split([' ', '\t'], 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            : [];
        return parts.Length > 0 ? parts : ByName(script);
    }

    private static string[] ByName(string script) => Path.GetExtension(script).ToUpperInvariant() switch
    {
        ".SH" => ["sh"],
        ".PY" => ["python3"],
        ".JS" => ["node"],
        _ => [],
    };

    private static string FirstLine(string script)
    {
        using var reader = new StreamReader(script);
        var start = new char[MaxFirstLine];
        var length = reader.ReadBlock(start, 0, start.Length);
        return new string(start, 0, length).Split('\n')[0];
    }
}
