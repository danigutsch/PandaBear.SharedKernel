namespace SharedKernel.Backups.Restic;

/// <summary>
/// The <c>windowsTask.vault</c> section: a program in a distribution of the Windows Subsystem for Linux, with the commands of
/// <see cref="VaultDeclaration"/>.
/// </summary>
/// <param name="Distribution">The name of the distribution.</param>
/// <param name="Program">The Linux path of the program, absolute or below <c>~/</c>, the home directory of the default user of the distribution.</param>
/// <param name="AccountPasswordItem">The vault item with the password of the REST server account.</param>
/// <param name="RepositoryPasswordItem">The vault item with the password of the restic repository.</param>
/// <param name="AccountPasswordField">The field with the password of the REST server account.</param>
/// <param name="RepositoryPasswordField">The field with the password of the restic repository.</param>
public sealed record WindowsVaultDeclaration(
    string Distribution,
    string Program,
    string AccountPasswordItem,
    string RepositoryPasswordItem,
    string AccountPasswordField = "password",
    string RepositoryPasswordField = "password")
{
    private const string PunctuationOfNames = "-_. ";

    /// <summary>Gets the first problem of the section, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !IsDistribution(Distribution) => "distribution must have 1 to 128 letters, digits, spaces, or -_. characters, and start with a letter or digit.",
        _ when !IsProgram(Program) => "program must be an absolute Linux path or start with ~/, without quotes, backslashes, : and =.",
        _ when !IsItem(AccountPasswordItem) => "accountPasswordItem must be the name of an item without quotes and backslashes.",
        _ when !IsItem(RepositoryPasswordItem) => "repositoryPasswordItem must be the name of an item without quotes and backslashes.",
        _ when !IsField(AccountPasswordField) => "accountPasswordField must be the name of a field without quotes and backslashes.",
        _ when !IsField(RepositoryPasswordField) => "repositoryPasswordField must be the name of a field without quotes and backslashes.",
        _ => null,
    };

    /// <summary>Reports whether a value is the path of a program, absolute or below the home directory.</summary>
    internal static bool IsProgram(string? value) =>
        BackupRules.IsHomePath(value) && IsPlain(value!) && value![^1] is not ('/' or '~') && value.AsSpan().IndexOfAny(':', '=') < 0;

    // WHY: Two programs, Windows and wsl.exe, take the command line apart. A name without these characters means the same to both.
    private static bool IsPlain(string value) => value.AsSpan().IndexOfAny('"', '\'', '\\') < 0;

    private static bool IsItem(string? value) => BackupRules.IsText(value, 256) && IsPlain(value!);

    private static bool IsField(string? value) => VaultDeclaration.IsField(value) && IsPlain(value!);

    private static bool IsDistribution(string? value) => value is { Length: > 0 and <= 128 }
        && char.IsAsciiLetterOrDigit(value[0])
        && value.All(static character => char.IsAsciiLetterOrDigit(character) || PunctuationOfNames.Contains(character, StringComparison.Ordinal));
}
