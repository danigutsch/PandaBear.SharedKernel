namespace SharedKernel.CI;

/// <summary>What <see cref="GreenTreeFinder"/> judges: the push of one commit, and the check that must have passed on its tree.</summary>
/// <param name="Root">The directory of the Git checkout at <paramref name="Commit"/>.</param>
/// <param name="EventName">The event that started the run, such as <c>push</c>.</param>
/// <param name="Commit">The full object ID of the pushed commit.</param>
/// <param name="Context">The status context of the check, or the start of it.</param>
/// <param name="ContextIsPrefix">Whether every context that starts with <paramref name="Context"/> belongs to the check, rather than only the equal one.</param>
public sealed record GreenTreeRequest(string Root, string EventName, string Commit, string Context, bool ContextIsPrefix);
