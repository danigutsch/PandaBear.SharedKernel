namespace SharedKernel.Workstation;

/// <summary>What the parser of PowerShell found in a script.</summary>
/// <param name="Comments">The starts of the comments of interest that stand between the statements of the script.</param>
/// <param name="Sources">The indexes of the scripts of interest that a statement of the script dot-sources before <paramref name="Stop"/>.</param>
/// <param name="Stop">The start of the first statement that ends the script, or <see langword="null"/>.</param>
internal sealed record PowerShellSyntax(IReadOnlyList<int> Comments, IReadOnlyList<int> Sources, int? Stop)
{
    /// <summary>What an empty script has.</summary>
    public static readonly PowerShellSyntax Empty = new([], [], null);
}
