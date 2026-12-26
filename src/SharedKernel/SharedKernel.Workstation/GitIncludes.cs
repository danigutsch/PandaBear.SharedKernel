using System.Text;

namespace SharedKernel.Workstation;

/// <summary>
/// Adds and removes the managed includes of a Git configuration. Every other byte stays. Git reads each result again, so an include is never
/// joined to an unfinished line, and a line that only looks like an include stays.
/// </summary>
/// <param name="git">Reads the results.</param>
internal sealed class GitIncludes(GitProgram git)
{
    /// <summary>Returns the lines that include a file below the home directory.</summary>
    public static byte[] Directive(string file) => Encoding.ASCII.GetBytes($"[include]\n    path = ~/{file}\n");

    /// <summary>Returns the configuration without any include of a file.</summary>
    public async Task<byte[]> Without(byte[] body, string file, CancellationToken cancellationToken)
    {
        if (body.AsSpan().IndexOf(Encoding.ASCII.GetBytes(file)) < 0)
        {
            return body;
        }

        var entry = Entry(file);
        var entries = await git.List(body, cancellationToken).ConfigureAwait(false);
        while (entries is not null && entries.Contains(entry))
        {
            if (await WithoutOne(body, file, entries, cancellationToken).ConfigureAwait(false) is not { } reduced)
            {
                break;
            }

            (body, entries) = reduced;
        }

        return body;
    }

    /// <summary>Returns the configuration with an include as its last entry.</summary>
    /// <exception cref="InvalidOperationException">Git cannot read the configuration, or its end goes on into the next line.</exception>
    public async Task<byte[]> Append(byte[] body, string file, CancellationToken cancellationToken)
    {
        var before = await git.List(body, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Git cannot read the installed configuration. Correct it first.");
        string[] separators = body.Length == 0 || body[^1] == '\n' ? [string.Empty, "\n"] : ["\n", "\n\n"];
        foreach (var separator in separators)
        {
            byte[] candidate = [.. body, .. Encoding.ASCII.GetBytes(separator), .. Directive(file)];
            var after = await git.List(candidate, cancellationToken).ConfigureAwait(false);
            if (after is not null && after.AsSpan().SequenceEqual([.. before, Entry(file)]))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("The end of the installed configuration goes on into the next line. End the file with a complete line.");
    }

    private static string Entry(string file) => $"include.path\n~/{file}";

    /// <summary>Removes the first line whose removal takes exactly one entry away.</summary>
    private async Task<(byte[] Body, string[] Entries)?> WithoutOne(byte[] body, string file, string[] entries, CancellationToken cancellationToken)
    {
        // WHY: Latin-1 maps one byte to one character, so every other byte comes back unchanged.
        var text = Encoding.Latin1.GetString(body);
        for (var start = 0; start < text.Length;)
        {
            var end = GitText.EndOfLine(text, start);
            if (text.AsSpan(start, end - start).Contains(file, StringComparison.Ordinal))
            {
                var candidate = Encoding.Latin1.GetBytes(WithoutLine(text, start, end));
                var read = await git.List(candidate, cancellationToken).ConfigureAwait(false);
                if (read is not null && LacksOne(read, entries, Entry(file)))
                {
                    return (candidate, read);
                }
            }

            start = end;
        }

        return null;
    }

    private static bool LacksOne(string[] after, string[] before, string entry) => Enumerable.Range(0, before.Length).Any(index =>
        before[index] == entry && after.AsSpan().SequenceEqual([.. before.AsSpan(0, index), .. before.AsSpan(index + 1)]));

    /// <summary>Returns the text without a line, and without the header of a section that the line leaves empty.</summary>
    private static string WithoutLine(string text, int start, int end)
    {
        var before = text.AsSpan(0, start).TrimEnd();
        var header = before.LastIndexOf('\n') + 1;
        if (before[header..].Trim().Equals("[include]", StringComparison.OrdinalIgnoreCase) && GitText.IsEndOfSection(text, end))
        {
            start = header;
        }

        return string.Concat(text.AsSpan(0, start), text.AsSpan(end));
    }
}
