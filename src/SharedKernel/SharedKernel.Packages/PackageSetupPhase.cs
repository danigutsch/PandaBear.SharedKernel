namespace SharedKernel.Packages;

/// <summary>The part of a setup run that a step belongs to. The packages are installed after <see cref="Tools"/> and before <see cref="Connections"/>.</summary>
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

    /// <summary>The snap connections, which need the installed snaps.</summary>
    Connections,
}
