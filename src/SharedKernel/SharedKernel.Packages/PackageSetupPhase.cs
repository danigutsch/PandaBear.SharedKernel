namespace SharedKernel.Packages;

/// <summary>
/// The part of a setup run that a step belongs to. The phases run in this order: everything that can run elevated comes before
/// <see cref="Elevation"/>, and everything that the account installs for itself comes after it.
/// </summary>
public enum PackageSetupPhase
{
    /// <summary>The vendor apt repositories, their signing keys, and the package index.</summary>
    Sources,

    /// <summary>The apt packages that provide package managers.</summary>
    Prerequisites,

    /// <summary>The system Flatpak remotes, which need the Flatpak program.</summary>
    Remotes,

    /// <summary>The declared apt, Flatpak, and snap packages, which root installs.</summary>
    SystemPackages,

    /// <summary>The snap connections, which need the installed snaps.</summary>
    Connections,

    /// <summary>The Nix installation, its daemon, and its experimental features.</summary>
    Nix,

    /// <summary>The end of all elevated work, where <c>sudo</c> forgets its cached credentials. It has a step only when that fails.</summary>
    Elevation,

    /// <summary>The tools that mise selects for the account.</summary>
    Tools,

    /// <summary>The setup commands that run before the packages of the account, such as the installer of a language toolchain.</summary>
    BeforePackages,

    /// <summary>The state of Homebrew itself: what is forbidden, the kind of each package, and the analytics setting.</summary>
    Homebrew,

    /// <summary>The declared packages that the account installs, such as those of cargo, npm, Homebrew, and WinGet.</summary>
    AccountPackages,

    /// <summary>The PowerShell modules of the account, which need the installed PowerShell.</summary>
    Modules,

    /// <summary>The setup commands that need the installed packages.</summary>
    AfterPackages,
}
