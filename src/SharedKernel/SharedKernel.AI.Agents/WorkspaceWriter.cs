using System.ComponentModel;
using System.Globalization;

namespace SharedKernel.AI.Agents;

/// <summary>The tools that change files.</summary>
internal sealed class WorkspaceWriter(AgentWorkspace workspace)
{
    /// <summary>Replaces one piece of text.</summary>
    /// <exception cref="AgentToolException">The file cannot be changed, or it is not clear where.</exception>
    internal async Task<string> Edit(
        [Description("The path of the file.")] string path,
        [Description("The text to replace, exactly as it is in the file, without line numbers. It must occur once.")] string oldText,
        [Description("The text to put there.")] string newText,
        CancellationToken ct = default)
    {
        var target = Changeable(path);
        var file = await TextFile.Read(target, ct).ConfigureAwait(false);

        // Models write \n. A file that uses \r\n everywhere keeps it.
        var usesReturns = file.Text.Contains("\r\n", StringComparison.Ordinal) && !file.Text.Replace("\r\n", "", StringComparison.Ordinal).Contains('\n', StringComparison.Ordinal);
        var (before, after) = usesReturns ? (WithReturns(oldText), WithReturns(newText)) : (oldText, newText);
        if (before.Length == 0)
        {
            throw new AgentToolException("The old text is empty. Use write_file to create a file.");
        }

        if (before == after)
        {
            throw new AgentToolException("The new text is the same as the old text.");
        }

        var position = file.Text.IndexOf(before, StringComparison.Ordinal);
        if (position < 0)
        {
            throw new AgentToolException($"The text does not occur in '{target.Relative}'. Read the file again: it must match exactly, with every space.");
        }

        var places = Places(file.Text, before);
        if (places > 1)
        {
            throw new AgentToolException(string.Create(CultureInfo.InvariantCulture, $"The text occurs {places} times in '{target.Relative}'. Add the lines around it, so that it occurs once."));
        }

        (file with { Text = string.Concat(file.Text.AsSpan(0, position), after, file.Text.AsSpan(position + before.Length)) }).Write(target);
        return string.Create(CultureInfo.InvariantCulture, $"Changed '{target.Relative}' at line {file.Text.AsSpan(0, position).Count('\n') + 1}.");
    }

    /// <summary>Creates or replaces a file.</summary>
    internal string Write([Description("The path of the file.")] string path, [Description("The whole content.")] string text)
    {
        var target = Changeable(path);
        var exists = Path.Exists(target.Full);
        if (exists)
        {
            TextFile.Require(target);
        }

        new TextFile(text, HasMark: false).Write(target);
        return exists ? $"Replaced '{target.Relative}'." : $"Created '{target.Relative}'.";
    }

    /// <summary>Deletes a file.</summary>
    internal string Delete([Description("The path of the file.")] string path)
    {
        var target = Changeable(path);
        TextFile.Require(target);
        TextFile.Guard(target, "cannot be deleted", () => File.Delete(target.Full));
        return $"Deleted '{target.Relative}'.";
    }

    private static string WithReturns(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal);

    private static int Places(string text, string part)
    {
        var count = 0;
        for (var at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private WorkspacePath Changeable(string path)
    {
        var target = workspace.Find(path);
        return workspace.CanChange(target.Relative) ? target : throw new AgentToolException($"'{target.Relative}' must not change in this step.");
    }
}
