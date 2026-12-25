namespace SharedKernel.Packages;

/// <summary>The Homebrew program of the declared prefix, or why it is not used. <c>PATH</c> is never searched for it.</summary>
/// <param name="Path">The absolute path of <c>brew</c>, or <see langword="null"/> when it must not be started.</param>
/// <param name="Problem">Why <c>brew</c> must not be started, or <see langword="null"/>.</param>
internal sealed record HomebrewProgram(string? Path, string? Problem)
{
    /// <summary>The value of <c>prefix</c> that selects the prefix of the platform.</summary>
    public const string Native = "native";

    private const string RootRefusal = "Homebrew never runs as root; run again as the account that owns it.";
    private const string IntelPrefix = "/usr/local";

    /// <summary>
    /// Checks that the current account owns the prefix, <c>brew</c>, and the home directory, whose configuration <c>brew</c> reads, and that it is not root. It runs only <c>id</c> and
    /// <c>stat</c> from fixed system paths.
    /// </summary>
    public static async Task<HomebrewProgram> Select(string prefix, PackageSetupHost host, CancellationToken cancellationToken)
    {
        if (host.RunsElevated)
        {
            return Unusable(RootRefusal);
        }

        var platform = host.EffectivePlatform;
        if ((prefix == Native ? NativePrefix(platform) : prefix) is not { } directory)
        {
            return Unusable($"Homebrew has no native prefix on {platform}.");
        }

        var (identity, identityFailure) = await PackageReaderSupport.Run(host.Observer, "/usr/bin/id", "id", ["-u"], cancellationToken).ConfigureAwait(false);
        var account = identity?.StandardOutput.Trim() ?? string.Empty;
        if (identityFailure is not null || account.Length == 0 || !account.All(char.IsAsciiDigit))
        {
            return Unusable($"The current account could not be determined. {identityFailure}".TrimEnd());
        }

        if (account == "0")
        {
            return Unusable(RootRefusal);
        }

        var brew = directory + "/bin/brew";
        var owned = directory == IntelPrefix ? IntelPrefix + "/Homebrew" : directory;
        string[] format = platform.StartsWith("osx-", StringComparison.Ordinal) ? ["-f", "%u"] : ["--format=%u"];
        var (owners, failure) = await PackageReaderSupport.Run(host.Observer, "/usr/bin/stat", "stat", [.. format, "--", owned, brew], cancellationToken).ConfigureAwait(false);
        if (failure is not null)
        {
            return Unusable($"{brew} was not found.");
        }

        if (owners!.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries) is not [var first, var second] || first != account || second != account)
        {
            return Unusable($"{owned} or {brew} does not belong to the current account, so Homebrew is not used.");
        }

        var (home, _) = await PackageReaderSupport.Run(host.Observer, "/usr/bin/stat", "stat", ["-L", .. format, "--", host.HomeDirectory], cancellationToken).ConfigureAwait(false);
        return home?.StandardOutput.Trim() == account
            ? new HomebrewProgram(brew, null)
            : Unusable($"The home directory {host.HomeDirectory} does not belong to the current account, so Homebrew is not used.");
    }

    private static HomebrewProgram Unusable(string problem) => new(null, problem);

    private static string? NativePrefix(string platform) => platform switch
    {
        "osx-arm64" => "/opt/homebrew",
        "osx-x64" => IntelPrefix,
        "linux-x64" or "linux-arm64" => "/home/linuxbrew/.linuxbrew",
        _ => null,
    };
}
