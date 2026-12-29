namespace SharedKernel.Packages;

/// <summary>What the check of a setup command found.</summary>
/// <param name="IsMet">Whether the condition holds, so the command is not needed.</param>
/// <param name="IsMissing">Whether the program of the check does not exist.</param>
/// <param name="Problem">Why it is not known whether the condition holds, or <see langword="null"/>.</param>
internal sealed record SetupCommandState(bool IsMet = false, bool IsMissing = false, string? Problem = null);
