namespace SharedKernel.Inventory.Tool;

/// <summary>Finds the lane an ansible command applies and checks that a lane is safe to use as a label value.</summary>
internal static class RecordRunLane
{
    // What makes a run a CHECK rather than an apply. Arguments are matched one by one, never against a flattened command line,
    // so an extra-var whose value contains "--check" cannot silence the record of a live apply.
    private static readonly string[] NotAnApply = ["--check", "-C", "--syntax-check", "--list-tasks", "--list-hosts"];
    private static readonly string[] TakesValue = ["-e", "--extra-vars", "-i", "--inventory", "-l", "--limit", "-t", "--tags"];

    /// <summary>Returns the lane, which is the stem of the playbook, or <see langword="null"/> when the command applies nothing.</summary>
    /// <param name="command">The command that was run.</param>
    public static string? Of(IReadOnlyList<string> command)
    {
        if (command.Count == 0 || command[0] != "ansible-playbook")
        {
            return null;
        }

        string? playbook = null;
        var skipValue = false;
        foreach (var argument in command.Skip(1))
        {
            if (skipValue)
            {
                skipValue = false;
            }
            else if (NotAnApply.Contains(argument, StringComparer.Ordinal))
            {
                return null;
            }
            else if (TakesValue.Contains(argument, StringComparer.Ordinal))
            {
                skipValue = true;
            }
            else if (!argument.StartsWith('-', StringComparison.Ordinal) && (argument.EndsWith(".yml", StringComparison.Ordinal) || argument.EndsWith(".yaml", StringComparison.Ordinal)))
            {
                // WHY: The inventory is passed with -i and skipped above, so the first bare playbook-shaped argument is the playbook.
                playbook ??= argument;
            }
        }

        return playbook is null ? null : Path.GetFileNameWithoutExtension(playbook);
    }

    /// <summary>Returns whether the lane is 1 to 64 letters, digits, <c>-</c>, <c>_</c> or <c>.</c> and starts with a letter or digit, so it cannot break out of a label value.</summary>
    /// <param name="lane">The lane.</param>
    public static bool Valid(string lane)
        => lane.Length is >= 1 and <= 64 && char.IsAsciiLetterOrDigit(lane[0]) && lane.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
}
