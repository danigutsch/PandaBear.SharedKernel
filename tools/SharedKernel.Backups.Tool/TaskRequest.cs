using SharedKernel.Backups.Restic;

namespace SharedKernel.Backups.Tool;

/// <summary>What a <c>task</c> command line asks for.</summary>
/// <param name="Declaration">The declared task.</param>
/// <param name="Worker">The approved worker to install, or <see langword="null"/>.</param>
/// <param name="Restic">The approved restic to install, or <see langword="null"/>.</param>
/// <param name="IsApply">Whether to change what differs.</param>
internal sealed record TaskRequest(WindowsTaskDeclaration Declaration, string? Worker, string? Restic, bool IsApply);
