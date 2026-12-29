namespace SharedKernel.Backups.Restic;

/// <summary>What a proof needs to know about the value of a member.</summary>
/// <param name="IsPresent">Whether it is a number, a Boolean, a text that is not blank, or a collection that is not empty.</param>
/// <param name="Text">The text, or <see langword="null"/> when the value is no text.</param>
internal readonly record struct RestoredValue(bool IsPresent, string? Text);
