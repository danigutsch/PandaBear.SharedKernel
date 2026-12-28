namespace SharedKernel.GitHubApp;

/// <summary>The one rule for a directory that only its owner may use. The GitHub App tool compiles this file too.</summary>
internal static class OwnerOnlyDirectory
{
    private const UnixFileMode GroupAndOthers = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
        | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

    /// <summary>
    /// Whether <paramref name="mode"/> gives group or others a permission. The set-group-ID and sticky bits give none, and
    /// a directory inherits the first from its parent.
    /// </summary>
    public static bool LetsOthersIn(UnixFileMode mode) => (mode & GroupAndOthers) != 0;
}
