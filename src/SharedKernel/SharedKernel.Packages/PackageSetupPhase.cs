namespace SharedKernel.Packages;

/// <summary>The part of a setup run that a step belongs to. The phases run in this order.</summary>
public enum PackageSetupPhase
{
    /// <summary>The vendor apt repositories, their signing keys, and the package index.</summary>
    Sources,

    /// <summary>The apt packages that provide package managers.</summary>
    Prerequisites,

    /// <summary>The system Flatpak remotes, which need the Flatpak program.</summary>
    Remotes,

    /// <summary>The tools that mise selects for the account.</summary>
    Tools,

    /// <summary>The state of Homebrew itself: what is forbidden, the kind of each package, and the analytics setting.</summary>
    Homebrew,

    /// <summary>The declared packages.</summary>
    Packages,

    /// <summary>The snap connections, which need the installed snaps.</summary>
    Connections,

    /// <summary>The PowerShell modules of the account, which need the installed PowerShell.</summary>
    Modules,
}
