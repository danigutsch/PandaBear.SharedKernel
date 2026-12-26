namespace SharedKernel.Workstation;

/// <summary>The directories of a Windows account that PowerShell needs to start and to name its profile.</summary>
/// <param name="Windows">The directory of Windows.</param>
/// <param name="System">The system directory.</param>
/// <param name="Profile">The home directory of the account.</param>
/// <param name="Local">The local application data.</param>
/// <param name="Roaming">The roaming application data.</param>
/// <param name="Programs">The directory of the installed programs.</param>
internal sealed record PowerShellEnvironment(string Windows, string System, string Profile, string Local, string Roaming, string Programs)
{
    /// <summary>Returns the directories of this account.</summary>
    public static PowerShellEnvironment Current() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        Environment.SystemDirectory,
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));

    /// <summary>
    /// Returns the variables of the system and the account that PowerShell gets on Windows. None of these comes from the caller.
    /// <see cref="PowerShellProgram"/> adds its own settings, and <c>DOTNET_ROOT</c> of the caller.
    /// </summary>
    /// <param name="temporary">The directory for the temporary files.</param>
    public IReadOnlyDictionary<string, string> Variables(string temporary) => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["APPDATA"] = Roaming,
        ["LOCALAPPDATA"] = Local,
        ["PATH"] = $"{System};{Windows}",
        ["ProgramFiles"] = Programs,
        ["SystemRoot"] = Windows,
        ["TEMP"] = temporary,
        ["TMP"] = temporary,
        ["USERPROFILE"] = Profile,
        ["windir"] = Windows,
    };
}
