namespace SharedKernel.Workstation;

/// <summary>The system in the guest.</summary>
/// <param name="User">The account that the host logs in to.</param>
/// <param name="CloudInit">The file of the repository with the cloud-init data, a template. It never holds a secret.</param>
/// <param name="Includes">The files that the template includes.</param>
/// <param name="SshPort">The port of the SSH server.</param>
/// <param name="FirstBootMinutes">How long an apply waits for the first start to end.</param>
internal sealed record GuestSystemSettings(
    string User, string CloudInit, IReadOnlyList<GuestInclude>? Includes = null, int SshPort = 22, int FirstBootMinutes = 5)
{
    /// <summary>Gets the files that the template includes.</summary>
    public IReadOnlyList<GuestInclude> Includes { get; } = Includes ?? [];

    /// <summary>Gets why the settings are invalid, or <see langword="null"/>.</summary>
    public string? Problem => GuestForm.First(
        (GuestForm.IsAccount(User), "user must be the name of an account."),
        (DeclarationRules.IsRelativePath(CloudInit), "cloudInit must be a path below the root with / separators."),
        (SshPort is >= 1 and <= 65535, "sshPort must be between 1 and 65535."),
        (FirstBootMinutes is >= 1 and <= 60, "firstBootMinutes must be between 1 and 60."))
        ?? Includes.Select(static (include, index) => GuestForm.Within($"includes[{index}]", include is null ? "variable must be there." : include.Problem))
            .FirstOrDefault(static problem => problem is not null)
        ?? DeclarationRules.Entries([.. Includes.Select(static include => include.Variable)], "includes", "a variable", static _ => true);
}
