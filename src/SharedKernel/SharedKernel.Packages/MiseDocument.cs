namespace SharedKernel.Packages;

/// <summary>The <c>mise</c> section of <c>.config/sharedkernel-packages.json</c>.</summary>
/// <param name="Tools">The tools that mise selects for the account.</param>
internal sealed record MiseDocument(MiseTool[] Tools);
