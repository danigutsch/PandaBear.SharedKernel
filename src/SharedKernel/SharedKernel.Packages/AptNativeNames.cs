using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Relates a native apt declaration to dpkg's literal multiarch package name.</summary>
internal static class AptNativeNames
{
    /// <summary>Accepts a native package name with an optional Debian architecture qualifier.</summary>
    internal static bool ValidDeclaration(string value)
    {
        var parts = value.Split(':');
        return AptBootstrap.ValidName(parts[0]) && (parts.Length == 1 || parts.Length == 2 && ValidArchitecture(parts[1]));
    }

    /// <summary>Strips a previously verified native architecture for the native apt transaction.</summary>
    internal static PackageRequirement Unqualified(PackageRequirement requirement)
    {
        var parts = requirement.Name.Value.Split(':');
        if (parts.Length == 1)
        {
            return requirement;
        }

        var name = PackageName.Create(parts[0]).Value;
        return requirement.Pin is null ? new PackageRequirement(name, requirement.Version) : PackageRequirement.Pinned(name, requirement.Pin);
    }

    /// <summary>Projects only an unqualified or native-qualified observation onto each declaration.</summary>
    internal static async Task<Result<IReadOnlyList<PackageChange>>> Plan(IProcessRunner observer, PackageSet desired, IReadOnlyList<InstalledPackage> installed, CancellationToken token)
    {
        Dictionary<string, PackageRequirement> requirements = new(StringComparer.Ordinal);
        foreach (var requirement in desired.Requirements)
        {
            if (!requirements.TryAdd(requirement.Name.Value.Split(':')[0], requirement))
            {
                return Result.Error<IReadOnlyList<PackageChange>>("The same native package is declared twice.");
            }
        }

        if (desired.Requirements.All(static requirement => !requirement.Name.Value.Contains(':', StringComparison.Ordinal))
            && !installed.Any(package => package.Name.Value.Split(':') is [var name, _] && requirements.ContainsKey(name)))
        {
            return Result.Ok(PackagePlanner.Plan(desired.Requirements, installed));
        }

        var read = await AptBootstrap.Command(observer, "dpkg", ["--print-architecture"], token).ConfigureAwait(false);
        var native = read.IsSuccess ? read.Value.TrimEnd('\r', '\n') : "";
        if (!ValidArchitecture(native) || desired.Requirements.Any(requirement => requirement.Name.Value.Split(':') is [_, var arch] && arch != native))
        {
            return Result.Error<IReadOnlyList<PackageChange>>("Every apt bootstrap requirement must use the target's native architecture.");
        }

        List<InstalledPackage> projected = [];
        HashSet<PackageName> seen = [];
        foreach (var package in installed)
        {
            var parts = package.Name.Value.Split(':');
            if (parts.Length > 2 || parts.Length == 2 && parts[1] != native || !requirements.TryGetValue(parts[0], out var requirement))
            {
                continue;
            }

            if (!seen.Add(requirement.Name))
            {
                return Result.Error<IReadOnlyList<PackageChange>>("dpkg reported two installed versions of a native package.");
            }

            projected.Add(new InstalledPackage(requirement.Name, package.Version));
        }

        return Result.Ok(PackagePlanner.Plan(desired.Requirements, projected));
    }

    private static bool ValidArchitecture(string value) => value.Length > 0 && char.IsAsciiLetterLower(value[0])
        && value.All(static c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');
}
