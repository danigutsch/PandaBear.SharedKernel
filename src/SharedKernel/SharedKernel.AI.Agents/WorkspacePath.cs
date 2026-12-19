namespace SharedKernel.AI.Agents;

/// <summary>A file of a workspace.</summary>
/// <param name="Full">The full path on this machine, which the model never sees.</param>
/// <param name="Relative">The path relative to the workspace.</param>
internal readonly record struct WorkspacePath(string Full, string Relative);
