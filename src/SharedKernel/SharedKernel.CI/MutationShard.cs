namespace SharedKernel.CI;

/// <summary>A named part of one Stryker.NET run, so that a large run can be split across jobs.</summary>
/// <param name="Name">Lowercase letters and digits in hyphen-separated words; <c>run-mutation-tests --shard</c> names it.</param>
/// <param name="ConfigFile">The <see cref="MutationConfiguration.ConfigFiles"/> entry that the shard runs.</param>
/// <param name="Mutate">Stryker <c>--mutate</c> glob patterns that replace the <c>mutate</c> list of the config for this shard.</param>
public sealed record MutationShard(string Name, string ConfigFile, IReadOnlyList<string> Mutate);
