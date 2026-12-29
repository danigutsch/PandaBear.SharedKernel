namespace SharedKernel.Backups.Restic;

/// <summary>
/// The <c>fleet.vault</c> section: a program with the commands <c>unlocked</c> and <c>get --field FIELD -- ITEM</c>, as rbw has them.
/// </summary>
/// <param name="Program">The absolute path of the program.</param>
/// <param name="AccountPasswordField">The field with the password of the REST server account.</param>
/// <param name="RepositoryPasswordField">The field with the password of the restic repository.</param>
public sealed record VaultDeclaration(string Program, string AccountPasswordField = "password", string RepositoryPasswordField = "password")
{
    /// <summary>Gets the first problem of the section, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        // WHY: A name would run whatever the PATH of the caller finds first, and that program gets to know the passwords.
        _ when !BackupRules.IsHomePath(Program) || Program[0] != '/' => "program must be an absolute path.",
        _ when !IsField(AccountPasswordField) => "accountPasswordField must be the name of a field.",
        _ when !IsField(RepositoryPasswordField) => "repositoryPasswordField must be the name of a field.",
        _ => null,
    };

    /// <summary>Reports whether a value is the name of a field that the program cannot read as an option.</summary>
    internal static bool IsField(string? value) => BackupRules.IsText(value, 128) && value![0] != '-';
}
