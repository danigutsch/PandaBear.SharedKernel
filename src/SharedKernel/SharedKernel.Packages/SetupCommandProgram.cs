namespace SharedKernel.Packages;

/// <summary>A program with fixed arguments. No shell reads them, and nothing in them is expanded.</summary>
/// <param name="Program">An absolute path, or one below the home directory that starts with <c>~/</c>.</param>
/// <param name="Arguments">Optional. The arguments.</param>
internal sealed record SetupCommandProgram(string Program, string[]? Arguments = null)
{
    /// <summary>Returns the command line for a reader. An empty argument or one with a space is in quotes.</summary>
    public override string ToString() => string.Join(
        ' ', [Program, .. (Arguments ?? []).Select(static argument => argument.Length == 0 || argument.Any(char.IsWhiteSpace) ? $"\"{argument}\"" : argument)]);
}
