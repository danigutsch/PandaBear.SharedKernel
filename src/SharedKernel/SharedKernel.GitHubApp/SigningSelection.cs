namespace SharedKernel.GitHubApp;

/// <summary>
/// Finds variables of the caller that can decide how <c>git</c> signs. <c>add-commit</c> gives <c>git</c> no such variable, so <c>git</c>
/// would sign with the key of the person instead, and an agent would ask that person's hardware key for a signature.
/// </summary>
public static class SigningSelection
{
    // WHY: Configuration can select a key directly, through an included file or through the committer, and git reads the
    // variables more leniently than a parser here would, so their presence decides and not their content.
    private static readonly string[] Variables =
    [
        "GIT_CONFIG_COUNT",
        "GIT_CONFIG_PARAMETERS",
        "GIT_CONFIG_GLOBAL",
        "GIT_CONFIG_SYSTEM",
        "GIT_COMMITTER_NAME",
        "GIT_COMMITTER_EMAIL",
    ];

    /// <summary>Refuses an environment that can select how commits are signed.</summary>
    /// <param name="readVariable">Reads an environment variable.</param>
    /// <exception cref="ArgumentNullException"><paramref name="readVariable"/> is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException">A variable can select it. The message names the variable and never its value.</exception>
    public static void Refuse(Func<string, string?> readVariable)
    {
        ArgumentNullException.ThrowIfNull(readVariable);
        if (Array.Find(Variables, name => !string.IsNullOrEmpty(readVariable(name))) is { } variable)
        {
            throw new GitHubAppException(
                $"The environment variable {variable} can select how git signs, as in the session of an agent. add-commit does not pass it on, so git would sign with the key of the person who owns this account. "
                + "Nothing was fetched or pushed. Let that person run this command in their own terminal, without the variable.")
            {
                Failure = GitHubAppFailure.InvalidInput,
            };
        }
    }
}
