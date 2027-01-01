using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;
using SharedKernel.Secrets.Age;
using SharedKernel.Secrets.Sops;

namespace SharedKernel.Secrets.Tool;

/// <summary>Opens the repository and finds the identity that a command line names.</summary>
internal static class CommandExecution
{
    private const string IdentityVariable = "SOPS_AGE_KEY_FILE";

    /// <summary>
    /// Sets an action that runs with the repository at the existing <c>--root</c>, or prints that the root is not an
    /// existing directory and returns <see cref="ToolExitCodes.NoResult"/>.
    /// </summary>
    public static void SetRootAction(
        Command command,
        RootOption rootOption,
        SecretsCommandLine environment,
        Func<ParseResult, SecretsRepository, CancellationToken, Task<int>> action) =>
        command.SetAction(async (parseResult, ct) =>
            await OpenRepository(parseResult, rootOption, environment, ct).ConfigureAwait(false) is { } repository
                ? await action(parseResult, repository, ct).ConfigureAwait(false)
                : ToolExitCodes.NoResult);

    /// <summary>Returns the repository at the existing <c>--root</c>, or writes that the root is not an existing directory and returns <see langword="null"/>.</summary>
    public static async Task<SecretsRepository?> OpenRepository(ParseResult parseResult, RootOption rootOption, SecretsCommandLine environment, CancellationToken ct)
    {
        try
        {
            return Repository(environment, rootOption.GetExistingDirectory(parseResult));
        }
        catch (DirectoryNotFoundException exception)
        {
            await parseResult.InvocationConfiguration.Error.WriteLineAsync(exception.Message.AsMemory(), ct).ConfigureAwait(false);
            return null;
        }
    }

    /// <summary>Returns the repository at a root.</summary>
    public static SecretsRepository Repository(SecretsCommandLine environment, string root) => new(
        root,
        new SecretsPrograms
        {
            Runner = environment.Runner,
            ExecutableResolver = environment.ExecutableResolver,
            Age = () => ProcessAgeTool.Find(environment.Runner, environment.ExecutableResolver),
            Sops = () => ProcessSopsTool.Find(environment.Runner, environment.ExecutableResolver),
            FileReadTimeout = environment.FileReadTimeout ?? TimeSpan.FromSeconds(5),
        });

    /// <summary>Returns the absolute identity path from <c>--identity</c> or <c>SOPS_AGE_KEY_FILE</c>, or <see langword="null"/> when neither is given.</summary>
    public static string? OptionalIdentity(ParseResult parseResult, FileOption identityOption, SecretsCommandLine environment)
    {
        var identity = parseResult.GetValue(identityOption) ?? environment.GetEnvironmentVariable(IdentityVariable);
        return string.IsNullOrEmpty(identity) ? null : Path.GetFullPath(identity, environment.WorkingDirectory);
    }

    /// <summary>Returns the absolute identity path from <c>--identity</c> or <c>SOPS_AGE_KEY_FILE</c>, or writes why there is none and returns <see langword="null"/>.</summary>
    public static async Task<string?> Identity(ParseResult parseResult, FileOption identityOption, SecretsCommandLine environment, CancellationToken ct)
    {
        var identity = parseResult.GetValue(identityOption) ?? environment.GetEnvironmentVariable(IdentityVariable);
        if (!string.IsNullOrEmpty(identity))
        {
            return Path.GetFullPath(identity, environment.WorkingDirectory);
        }

        await parseResult.InvocationConfiguration.Error.WriteLineAsync(
            $"No identity file: pass --identity <path> or set {IdentityVariable} to the path of an identity file.".AsMemory(),
            ct).ConfigureAwait(false);
        return null;
    }
}
