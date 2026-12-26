namespace SharedKernel.Workstation;

/// <summary>
/// The program that takes the place of the bridge, for <see cref="Processes.ProcessReplacement.ForwardArguments"/>.
/// </summary>
public sealed class GitHubCliLaunch
{
    /// <summary>Creates a launch.</summary>
    internal GitHubCliLaunch(string program, IReadOnlyDictionary<string, string?> environment, bool ownerOnlyFiles)
    {
        Program = program;
        Environment = environment;
        OwnerOnlyFiles = ownerOnlyFiles;
    }

    /// <summary>Gets the absolute path of the program.</summary>
    public string Program { get; }

    /// <summary>
    /// Gets the variables to set, or to remove with <see langword="null"/>. They hold the token of the account, so do not print or store them.
    /// </summary>
    public IReadOnlyDictionary<string, string?> Environment { get; }

    /// <summary>Gets whether only the owner may use the files that the program creates.</summary>
    public bool OwnerOnlyFiles { get; }
}
