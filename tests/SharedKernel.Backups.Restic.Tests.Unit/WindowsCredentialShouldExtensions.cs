namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Checks the results of the credential file of the scheduled backup.</summary>
internal static class WindowsCredentialShouldExtensions
{
    private static readonly string[] Secrets =
    [
        WindowsCredentialScenario.AccountPassword, WindowsCredentialScenario.RepositoryPassword, WindowsCredentialScenario.Diagnostic, "laptop account", "laptop repository",
    ];

    /// <summary>Checks that a refusal has a message without a secret, and that no file or directory changed.</summary>
    public static void ShouldHaveRefused(this WindowsCredentialScenario scenario, InvalidOperationException exception, string message)
    {
        exception.Message.ShouldContain(message, StringComparison.Ordinal);
        exception.Message.ShouldHoldNoSecret();
        scenario.Files.Changes.Where(static change => !change.StartsWith("lock ", StringComparison.Ordinal)).ShouldBeEmpty("a refused run changes no file");
    }

    /// <summary>Checks that a text has no password, no item, and no output of a program.</summary>
    public static void ShouldHoldNoSecret(this string text) =>
        Secrets.ShouldAllSatisfy(secret => text.ShouldNotContain(secret, StringComparison.Ordinal));
}
