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
    private const string IdProgram = "/usr/bin/id";

    /// <summary>Gets the service account that <c>brew</c> must run as, or <see langword="null"/> when the current account runs it.</summary>
    public string? Service { get; private init; }

    /// <summary>Gets the excluded account that owns the prefix, or <see langword="null"/>. Homebrew is then left out, which is not a problem of the host.</summary>
    public string? ExcludedOwner { get; private init; }

    /// <summary>Gets the prefix, when the current account, the service account, or the excluded account owns it.</summary>
    public string? Prefix { get; private init; }

    /// <summary>
    /// Checks that the prefix and <c>brew</c> belong to the declared service owner, or to the current account when none is declared, that
    /// the home directory, whose configuration <c>brew</c> reads, belongs to the current account, and that no account is root. It runs
    /// only <c>id</c> and <c>stat</c> from fixed system paths.
    /// </summary>
    public static async Task<HomebrewProgram> Select(HomebrewDocument section, PackageSetupHost host, CancellationToken cancellationToken)
    {
        if (host.RunsElevated)
        {
            return Unusable(RootRefusal);
        }

        var platform = host.EffectivePlatform;
        var prefix = section.Prefix ?? Native;
        if ((prefix == Native ? NativePrefix(platform) : prefix) is not { } directory)
        {
            return Unusable($"Homebrew has no native prefix on {platform}.");
        }

        var (account, unknownAccount) = await AccountId(host, null, "The current account", cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return Unusable(unknownAccount!);
        }

        if (section.ExcludedOwner is { } excluded && await ExcludedAccount(host, excluded, cancellationToken).ConfigureAwait(false) is { } refusal)
        {
            return Unusable(refusal);
        }

        var (owner, unknownOwner) = section.ServiceOwner is { } service
            ? await AccountId(host, service, $"The account {service}", cancellationToken).ConfigureAwait(false)
            : (account, null);
        if (owner is null)
        {
            return Unusable(unknownOwner!);
        }

        var brew = directory + "/bin/brew";
        var owned = directory == IntelPrefix ? IntelPrefix + "/Homebrew" : directory;
        if (await Owners(host, ["--", owned, brew], cancellationToken).ConfigureAwait(false) is not { } owners)
        {
            return Unusable($"{brew} was not found.");
        }

        if (owners is not [var first, var second] || first != owner || second != owner)
        {
            return await Foreign(section, host, owned, directory, owners, cancellationToken).ConfigureAwait(false);
        }

        return await Owners(host, ["-L", "--", host.HomeDirectory], cancellationToken).ConfigureAwait(false) is [var home] && home == account
            ? new HomebrewProgram(brew, null) { Service = owner == account ? null : section.ServiceOwner, Prefix = directory }
            : Unusable($"The home directory {host.HomeDirectory} does not belong to the current account, so Homebrew is not used.");
    }

    private static HomebrewProgram Unusable(string problem) => new(null, problem);

    /// <summary>Reports a prefix that the expected account does not own, which only an excluded account may do without a problem.</summary>
    private static async Task<HomebrewProgram> Foreign(
        HomebrewDocument section, PackageSetupHost host, string owned, string prefix, string[] owners, CancellationToken cancellationToken)
    {
        if (section.ExcludedOwner is { } excluded)
        {
            var (id, _) = await AccountId(host, excluded, excluded, cancellationToken).ConfigureAwait(false);
            if (id is not null && owners is [var first, var second] && first == id && second == id)
            {
                return Unusable($"{owned} belongs to the excluded account {excluded}, so Homebrew is not used.") with { ExcludedOwner = excluded, Prefix = prefix };
            }
        }

        var expected = section.ServiceOwner is { } service ? $"the declared owner {service}" : "the current account";
        return Unusable($"{owned} or {prefix}/bin/brew does not belong to {expected}, so Homebrew is not used.");
    }

    /// <summary>Returns why the current account must not use Homebrew when <paramref name="excluded"/> is declared, or <see langword="null"/>.</summary>
    private static async Task<string?> ExcludedAccount(PackageSetupHost host, string excluded, CancellationToken cancellationToken)
    {
        var (output, _) = await PackageReaderSupport.Run(host.Observer, IdProgram, "id", ["-un"], cancellationToken).ConfigureAwait(false);
        var name = output?.StandardOutput.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return "The name of the current account could not be determined.";
        }

        return name == excluded ? $"The declaration excludes the current account {excluded}, so Homebrew is not used." : null;
    }

    /// <summary>Returns the user ID of <paramref name="name"/>, or of the current account, or why it cannot be used.</summary>
    private static async Task<(string? Id, string? Problem)> AccountId(PackageSetupHost host, string? name, string subject, CancellationToken cancellationToken)
    {
        string[] arguments = name is null ? ["-u"] : ["-u", name];
        var (identity, failure) = await PackageReaderSupport.Run(host.Observer, IdProgram, "id", arguments, cancellationToken).ConfigureAwait(false);
        var id = identity?.StandardOutput.Trim() ?? string.Empty;
        if (failure is not null || id.Length == 0 || !id.All(char.IsAsciiDigit))
        {
            return (null, $"{subject} could not be determined. {failure}".TrimEnd());
        }

        return id == "0" ? (null, RootRefusal) : (id, null);
    }

    /// <summary>Returns the user ID of the owner of each path, or <see langword="null"/> when <c>stat</c> fails. The last arguments are the paths.</summary>
    private static async Task<string[]?> Owners(PackageSetupHost host, string[] arguments, CancellationToken cancellationToken)
    {
        string[] format = host.EffectivePlatform.StartsWith("osx-", StringComparison.Ordinal) ? ["-f", "%u"] : ["--format=%u"];
        var separator = Array.IndexOf(arguments, "--");
        var (output, _) = await PackageReaderSupport.Run(
            host.Observer, "/usr/bin/stat", "stat", [.. arguments[..separator], .. format, .. arguments[separator..]], cancellationToken).ConfigureAwait(false);
        return output?.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static string? NativePrefix(string platform) => platform switch
    {
        "osx-arm64" => "/opt/homebrew",
        "osx-x64" => IntelPrefix,
        "linux-x64" or "linux-arm64" => "/home/linuxbrew/.linuxbrew",
        _ => null,
    };
}
