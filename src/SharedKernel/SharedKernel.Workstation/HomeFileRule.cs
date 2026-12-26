namespace SharedKernel.Workstation;

/// <summary>How the step treats the files of one kind.</summary>
/// <param name="Kind">Makes the content.</param>
/// <param name="Access">Which permissions the target has.</param>
/// <param name="KeepsExisting">Whether a target that exists needs no change, whatever it holds.</param>
internal sealed record HomeFileRule(IHomeFileKind Kind, HomeFileAccess Access, bool KeepsExisting = false);
