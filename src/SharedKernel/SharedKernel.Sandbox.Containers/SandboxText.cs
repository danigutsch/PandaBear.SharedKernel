namespace SharedKernel.Sandbox.Containers;

/// <summary>Text that a command wrote, shortened to its limit.</summary>
/// <param name="Text">The end of the text.</param>
/// <param name="IsShortened">Whether the beginning is missing.</param>
public sealed record SandboxText(string Text, bool IsShortened);
