using System.ComponentModel;
using System.Globalization;
using System.IO.Enumeration;
using System.Text.RegularExpressions;

namespace SharedKernel.AI.Agents;

/// <summary>The tools that list, search and read files.</summary>
internal sealed class WorkspaceReader(AgentWorkspace workspace)
{
    private const int MostFiles = 300;
    private const int MostMatches = 100;
    private const int MostLines = 500;
    private const int MostCharacters = 1000;
    private const int MostSearched = 20_000;

    /// <summary>Lists files.</summary>
    public string List(
        [Description("The directory to list, with everything below it.")] string path = ".",
        [Description("Only files with this name, where * stands for any text, such as *.cs.")] string name = "*",
        CancellationToken ct = default)
    {
        var (files, unreadable) = Named(path, name, ct);
        List<string> lines = files.Count == 0 ? ["No files match."] : [.. files.Take(MostFiles).Select(static file => file.Relative)];
        if (files.Count > MostFiles)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"({files.Count - MostFiles} more files. Narrow the path or the name.)"));
        }

        return Answer(lines, unreadable);
    }

    /// <summary>Searches files.</summary>
    public async Task<string> Search(
        [Description("A regular expression, which is matched against each line. It is case-sensitive and has no lookarounds.")] string pattern,
        [Description("The directory to search, with everything below it.")] string path = ".",
        [Description("Only files with this name, where * stands for any text, such as *.cs.")] string name = "*",
        CancellationToken ct = default)
    {
        var expression = Expression(pattern);
        var (files, unreadable) = Named(path, name, ct);
        var found = new List<string>();
        var skipped = 0;
        var shortened = 0;
        foreach (var file in files)
        {
            if (await TextOrNull(file, ct).ConfigureAwait(false) is not { } text)
            {
                skipped++;
                continue;
            }

            var lines = Lines(text);
            shortened += lines.Count(static line => line.Length > MostSearched);
            found.AddRange(Matches(file, lines, expression, ct).Take(MostMatches + 1 - found.Count));
            if (found.Count > MostMatches)
            {
                found[^1] = "(There are more. Narrow the pattern, the path or the name.)";
                return string.Join('\n', found);
            }
        }

        if (found.Count == 0)
        {
            found.Add("No lines match.");
        }

        if (skipped > 0)
        {
            found.Add(string.Create(CultureInfo.InvariantCulture, $"(Not searched, because they are no text or too large: {skipped} {(skipped == 1 ? "file" : "files")}.)"));
        }

        if (shortened > 0)
        {
            found.Add(string.Create(CultureInfo.InvariantCulture, $"(Lines of which only the first {MostSearched} characters were searched: {shortened}.)"));
        }

        return Answer(found, unreadable);
    }

    /// <summary>Reads a part of a file.</summary>
    /// <exception cref="AgentToolException">The file cannot be read, or has fewer lines.</exception>
    public async Task<string> Read(
        [Description("The path of the file.")] string path,
        [Description("The first line to read, from 1.")] int start = 1,
        [Description("How many lines to read, at most 500.")] int count = 200,
        CancellationToken ct = default)
    {
        var file = await TextFile.Read(workspace.Find(path), ct).ConfigureAwait(false);
        var lines = Lines(file.Text);
        if (lines.Length == 0)
        {
            return "The file is empty.";
        }

        var first = Math.Max(start, 1);
        if (first > lines.Length)
        {
            throw new AgentToolException(string.Create(CultureInfo.InvariantCulture, $"The file has only {lines.Length} lines."));
        }

        var part = lines.Skip(first - 1).Take(Math.Clamp(count, 1, MostLines)).Select((line, index) => string.Create(CultureInfo.InvariantCulture, $"{first + index}\t{Shorten(line)}")).ToList();
        var next = first + part.Count;
        if (next <= lines.Length)
        {
            part.Add(string.Create(CultureInfo.InvariantCulture, $"(The file has {lines.Length} lines. Read on from line {next}.)"));
        }

        return string.Join('\n', part);
    }

    private static Regex Expression(string pattern)
    {
        try
        {
            // WORKAROUND: This engine takes linear time, so a limit for the length of a line also limits the time. Its own time limit is not used, because in
            // .NET 11.0.1 large patterns then miss matches.
            return new Regex(pattern, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            throw new AgentToolException($"The pattern cannot be used: {exception.Message}", exception);
        }
    }

    private static IEnumerable<string> Matches(WorkspacePath file, string[] lines, Regex expression, CancellationToken ct)
    {
        foreach (var (number, line) in lines.Index())
        {
            ct.ThrowIfCancellationRequested();
            if (expression.IsMatch(line.AsSpan(0, Math.Min(line.Length, MostSearched))))
            {
                yield return string.Create(CultureInfo.InvariantCulture, $"{file.Relative}:{number + 1}: {Shorten(line)}");
            }
        }
    }

    private static string Answer(List<string> lines, int unreadable) =>
        string.Join('\n', unreadable == 0 ? lines : lines.Append(string.Create(CultureInfo.InvariantCulture, $"(Directories that cannot be read: {unreadable}.)")));

    private static async Task<string?> TextOrNull(WorkspacePath file, CancellationToken ct)
    {
        try
        {
            var content = await TextFile.Read(file, ct).ConfigureAwait(false);
            return content.Text;
        }
        catch (AgentToolException)
        {
            return null;
        }
    }

    private static string[] Lines(string text)
    {
        // WHY: Commands and compilers count lines like this too, so a form feed or another rare sign does not start one.
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        return lines[^1].Length == 0 ? lines[..^1] : lines;
    }

    private static string Shorten(string line)
    {
        var length = SessionText.Boundary(line, MostCharacters);
        return line.Length <= MostCharacters ? line : string.Create(CultureInfo.InvariantCulture, $"{line.AsSpan(0, length)} ({line.Length - length} more characters)");
    }

    private WorkspaceFiles Named(string path, string name, CancellationToken ct)
    {
        var pattern = name.StartsWith("**/", StringComparison.Ordinal) ? name[3..] : name;
        var isPath = pattern.Contains('/', StringComparison.Ordinal);
        var all = WorkspaceFiles.In(workspace, workspace.FindDirectory(path), WorkspaceFiles.Most, ct);
        return all with { Files = [.. all.Files.Where(file => FileSystemName.MatchesSimpleExpression(pattern, isPath ? file.Relative : Path.GetFileName(file.Relative), ignoreCase: false))] };
    }
}
