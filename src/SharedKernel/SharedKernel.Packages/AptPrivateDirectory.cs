using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Scopes a privileged temporary guest directory to one apt transaction.</summary>
internal static class AptPrivateDirectory
{
    private const string Prefix = "/var/tmp/apt-bootstrap.";

    /// <summary>Runs a transaction in its private directory and removes it on success, failure or cancellation.</summary>
    internal static async Task<Result> Run(IProcessRunner runner, Func<string, CancellationToken, Task<Result>> action, CancellationToken token)
    {
        var create = await AptBootstrap.Command(runner, "mktemp", ["--directory", "--", Prefix + "XXXXXXXXXX"], token).ConfigureAwait(false);
        if (create.IsFailure)
        {
            return create.ToResult();
        }

        var directory = create.Value.TrimEnd('\r', '\n');
        if (directory.Length != Prefix.Length + 10 || !directory.StartsWith(Prefix, StringComparison.Ordinal) || !directory[Prefix.Length..].All(char.IsAsciiLetterOrDigit))
        {
            return Result.Error("mktemp did not return the expected private target directory.");
        }

        Result result;
        Result<string> cleanup;
        try
        {
            result = await action(directory, token).ConfigureAwait(false);
        }
        finally
        {
            cleanup = await AptBootstrap.Command(runner, "rm", ["--recursive", "--force", "--", directory], CancellationToken.None).ConfigureAwait(false);
        }

        return result.IsSuccess && cleanup.IsFailure ? cleanup.ToResult() : result;
    }
}
