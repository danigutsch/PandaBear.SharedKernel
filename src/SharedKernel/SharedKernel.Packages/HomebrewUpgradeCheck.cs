namespace SharedKernel.Packages;

/// <summary>Whether an observation of Homebrew also reads the available upgrades.</summary>
internal enum HomebrewUpgradeCheck
{
    /// <summary>They are not read, because nobody sees them.</summary>
    Skip,

    /// <summary>They are read, unless a service account runs <c>brew</c>: <c>sudo</c> drops the variable that keeps <c>brew outdated</c> from updating Homebrew.</summary>
    WithoutChanges,

    /// <summary>They are read also when that can update Homebrew itself, because the run may change the host.</summary>
    AfterApply,
}
