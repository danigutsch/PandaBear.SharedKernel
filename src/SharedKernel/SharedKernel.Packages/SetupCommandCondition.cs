namespace SharedKernel.Packages;

/// <summary>The read-only command that tells whether a setup command is still needed. Without a rule for the output, exit code 0 is the condition.</summary>
/// <param name="Program">An absolute path, or one below the home directory that starts with <c>~/</c>.</param>
/// <param name="Arguments">Optional. The arguments.</param>
/// <param name="OutputStartsWith">Optional. The text that the standard output must start with.</param>
/// <param name="HasOutput">Optional. <see langword="true"/> when the standard output must hold more than white space. It cannot be combined with <paramref name="OutputStartsWith"/>.</param>
internal sealed record SetupCommandCondition(string Program, string[]? Arguments = null, string? OutputStartsWith = null, bool? HasOutput = null)
{
    /// <summary>Reports whether the standard output of a program that exited with 0 meets the condition.</summary>
    public bool IsMetBy(string output) =>
        (HasOutput != true || !string.IsNullOrWhiteSpace(output)) && (OutputStartsWith is null || output.StartsWith(OutputStartsWith, StringComparison.Ordinal));
}
