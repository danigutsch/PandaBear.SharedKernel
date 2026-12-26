namespace SharedKernel.Backups.Restic;

/// <summary>
/// The <c>fleet.vault</c> section: a program with the commands <c>unlocked</c> and <c>get --field FIELD -- ITEM</c>, as rbw has them.
/// </summary>
/// <param name="Program">The absolute path of the program, or its name on the <c>PATH</c>.</param>
/// <param name="AccountPasswordField">The field with the password of the REST server account.</param>
/// <param name="RepositoryPasswordField">The field with the password of the restic repository.</param>
public sealed record VaultDeclaration(string Program, string AccountPasswordField = "password", string RepositoryPasswordField = "password")
{
    /// <summary>Gets the first problem of the section, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !BackupRules.IsSegment(Program) && !(BackupRules.IsHomePath(Program) && Program[0] == '/') =>
            "program must be a name or an absolute path.",
        _ when !IsField(AccountPasswordField) => "accountPasswordField must be the name of a field.",
        _ when !IsField(RepositoryPasswordField) => "repositoryPasswordField must be the name of a field.",
        _ => null,
    };

    private static bool IsField(string? value) => BackupRules.IsText(value, 128) && value![0] != '-';
}
