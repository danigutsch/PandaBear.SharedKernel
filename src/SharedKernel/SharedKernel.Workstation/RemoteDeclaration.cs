namespace SharedKernel.Workstation;

/// <summary>The machine that a profile describes when another computer sets it up through SSH.</summary>
/// <param name="host">The host as the SSH configuration of the operator names it.</param>
/// <param name="directory">The directory for the files, relative to the home directory of the login on the machine.</param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
internal sealed class RemoteDeclaration(string host, string directory)
{
    /// <summary>Gets the host as the SSH configuration of the operator names it.</summary>
    public string Host { get; } = host ?? throw new ArgumentNullException(nameof(host));

    /// <summary>Gets the directory for the files, relative to the home directory of the login.</summary>
    public string Directory { get; } = directory ?? throw new ArgumentNullException(nameof(directory));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    public string? Problem => this switch
    {
        _ when !DeclarationRules.IsName(Host, "._-") => "host must be a name of letters, digits, ., _, and - that does not start with -.",
        _ when !DeclarationRules.IsRelativePath(Directory) => "directory must be a relative path below the home directory, without . or .. segments.",
        _ => null,
    };
}
