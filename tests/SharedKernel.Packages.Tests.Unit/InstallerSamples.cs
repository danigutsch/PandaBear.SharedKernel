namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Builds installers and changes with synthetic programs and directories.</summary>
internal static class InstallerSamples
{
    /// <summary>The synthetic directory the programs start in.</summary>
    public const string Home = "/home/synthetic";

    /// <summary>Resolves every program to a fake absolute path.</summary>
    public static ExecutableMap Executables() => new(static command => "/fake/" + command);

    /// <summary>Creates an installer over <paramref name="runner"/>.</summary>
    public static SystemPackageInstaller Installer(IProcessRunner runner, PackageInstallationPolicy policy) => new(Executables(), runner, policy, Home);

    /// <summary>Creates an installation of <paramref name="name"/>, at <paramref name="version"/> when given.</summary>
    public static PackageChange Change(string name, string? version) => new(PackageChangeKind.Install, PackageFactory.Require(name, version));
}
