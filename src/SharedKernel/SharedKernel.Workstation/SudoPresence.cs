namespace SharedKernel.Workstation;

/// <summary>What is known about <c>/usr/bin/sudo</c>. SharedKernel.Packages compiles this file too.</summary>
internal enum SudoPresence
{
    /// <summary>It exists and can elevate, or nothing says that it cannot.</summary>
    CanElevate,

    /// <summary>It exists, but it is no program that runs as its owner, or no program of this process can gain rights.</summary>
    CannotElevate,

    /// <summary>It does not exist.</summary>
    Missing,
}
