namespace SharedKernel.CI;

/// <summary>The Stryker.NET runs of <c>run-mutation-tests</c>.</summary>
/// <param name="StrykerVersion">The exact <c>dotnet-stryker</c> package version that the command installs and runs.</param>
/// <param name="ConfigFiles">Repository-relative Stryker config files, run in order from their directories.</param>
/// <param name="Shards">Optional named parts of a config file's run. A run without <c>--shard</c> ignores them and mutates the whole config.</param>
public sealed record MutationConfiguration(string StrykerVersion, IReadOnlyList<string> ConfigFiles, IReadOnlyList<MutationShard>? Shards = null);
