namespace SharedKernel.Workstation;

/// <summary>What the parser of PowerShell found in a script.</summary>
/// <param name="Sources">The constant paths that a statement of the script dot-sources before <paramref name="Stop"/>.</param>
/// <param name="Stop">The start of the first statement that ends the script, or <see langword="null"/>.</param>
internal sealed record PowerShellSyntax(IReadOnlyList<string> Sources, int? Stop)
{
    /// <summary>What an empty script has.</summary>
    public static readonly PowerShellSyntax Empty = new([], null);
}
