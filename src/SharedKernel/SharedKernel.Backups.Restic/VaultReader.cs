using SharedKernel.Processes;

namespace SharedKernel.Backups.Restic;

/// <summary>Reads passwords with a program that has the commands <c>unlocked</c> and <c>get --field FIELD -- ITEM</c>.</summary>
/// <param name="accountPasswordField">The field with the password of the account.</param>
/// <param name="repositoryPasswordField">The field with the password of the repository.</param>
/// <param name="run">Runs the program with arguments.</param>
internal sealed class VaultReader(
    string accountPasswordField, string repositoryPasswordField, Func<string[], CancellationToken, Task<ProcessOutput>> run)
{
    private const int MaxLength = 8192;

    /// <summary>Returns the credentials of a repository.</summary>
    /// <exception cref="InvalidOperationException">The vault is missing or locked, or has no such value. The message holds no value and no name of an item.</exception>
    public async Task<RepositoryCredentials> Read(FleetRepository repository, CancellationToken cancellationToken)
    {
        var state = await run(["unlocked"], cancellationToken).ConfigureAwait(false);
        if (state.ExitCode != 0)
        {
            throw new InvalidOperationException("The vault is locked. Unlock it and try again.");
        }

        var accountPassword = await Value(accountPasswordField, repository.AccountPasswordItem, "account", cancellationToken).ConfigureAwait(false);
        var password = await Value(repositoryPasswordField, repository.RepositoryPasswordItem, "repository", cancellationToken).ConfigureAwait(false);
        return new RepositoryCredentials(repository.Address, password, repository.Account, accountPassword);
    }

    private async Task<string> Value(string field, string item, string owner, CancellationToken cancellationToken)
    {
        var output = await run(["get", "--field", field, "--", item], cancellationToken).ConfigureAwait(false);
        var value = output.StandardOutput.TrimEnd('\r', '\n');
        return output.ExitCode == 0 && value.Length is > 0 and <= MaxLength && !value.Any(char.IsControl)
            ? value
            : throw new InvalidOperationException($"The vault has no usable password of the {owner} for the machine.");
    }
}
