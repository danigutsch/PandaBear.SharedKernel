namespace SharedKernel.Forge;

/// <summary>What a train works with: the forge, the Git work, the rules, the clock and the pauses.</summary>
/// <param name="Forge">The forge that hosts the repository.</param>
/// <param name="Git">The Git work in the clone.</param>
/// <param name="Policy">The rules of the repository.</param>
/// <param name="Time">The clock.</param>
/// <param name="Delay">Pauses between two rounds.</param>
internal sealed record TrainParts(IPullRequestForge Forge, ITrainGit Git, TrainPolicy Policy, TimeProvider Time, Func<TimeSpan, CancellationToken, Task> Delay);
