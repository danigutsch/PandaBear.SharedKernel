namespace SharedKernel.Forge;

/// <summary>One job of a CI run on the forge.</summary>
/// <param name="RunNumber">The number of its run, as the address of the run shows it.</param>
/// <param name="HeadSha">The commit that the run is for.</param>
/// <param name="Status">The state of the job, such as <c>success</c>, <c>failure</c>, <c>cancelled</c> or <c>running</c>.</param>
public sealed record ActionTask(long RunNumber, string HeadSha, string Status);
