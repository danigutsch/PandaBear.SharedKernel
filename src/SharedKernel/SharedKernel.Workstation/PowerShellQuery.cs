namespace SharedKernel.Workstation;

/// <summary>What the parser of PowerShell is asked about a script.</summary>
/// <param name="Text">The script, which is only parsed and never run.</param>
/// <param name="Offsets">The starts of the comments of interest.</param>
/// <param name="Paths">The scripts of interest, with <c>/</c> separators.</param>
internal sealed record PowerShellQuery(string Text, IReadOnlyList<int> Offsets, IReadOnlyList<string> Paths);
