using System.Security.Cryptography;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Hands content to root through copies that only root can change.</summary>
internal static class VerifiedCopies
{
    /// <summary>
    /// Root copies the files into its own private directory, checks that every copy is a regular file with the given content, and
    /// only then runs <paramref name="action"/>. A program of the same account can exchange a staged file, also for a link to a file
    /// that changes later, but not a copy. The directory is removed afterwards.
    /// </summary>
    /// <param name="privileged">Runs the programs as root.</param>
    /// <param name="files">The plain name and the content of each file.</param>
    /// <param name="action">Uses the copies, which have their plain names in the directory that it gets.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    public static async Task<Result> Use(
        IProcessRunner privileged,
        IReadOnlyList<(string Name, ReadOnlyMemory<byte> Content)> files,
        Func<string, CancellationToken, Task<Result>> action,
        CancellationToken cancellationToken)
    {
        var staging = Directory.CreateTempSubdirectory("sharedkernel-packages-");
        try
        {
            foreach (var (name, content) in files)
            {
                await File.WriteAllBytesAsync(Path.Combine(staging.FullName, name), content, cancellationToken).ConfigureAwait(false);
            }

            return await AptPrivateDirectory.Run(
                privileged,
                async (directory, token) =>
                {
                    var copied = await Copy(privileged, files, staging.FullName, directory, token).ConfigureAwait(false);
                    return copied.IsFailure ? copied : await action(directory, token).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            staging.Delete(recursive: true);
        }
    }

    /// <summary>Reports whether the file at <paramref name="path"/> can be read and has the digest <paramref name="sha256"/> in lower case.</summary>
    public static async Task<bool> HasDigest(IProcessRunner runner, string path, string sha256, CancellationToken cancellationToken)
    {
        var digest = await AptBootstrap.Command(runner, "sha256sum", ["--", path], cancellationToken).ConfigureAwait(false);
        return digest.IsSuccess && digest.Value.TrimEnd('\n') == $"{sha256}  {path}";
    }

    /// <summary>
    /// Copies the staged files and checks the copies. The type is checked before the digest, because a copied link leads outside the
    /// private directory, to content that can change after the check.
    /// </summary>
    private static async Task<Result> Copy(
        IProcessRunner privileged, IReadOnlyList<(string Name, ReadOnlyMemory<byte> Content)> files, string staging, string directory, CancellationToken cancellationToken)
    {
        var copy = await AptBootstrap.Command(
            privileged,
            "cp",
            ["--no-dereference", "--target-directory=" + directory, "--", .. files.Select(file => Path.Combine(staging, file.Name))],
            cancellationToken).ConfigureAwait(false);
        if (copy.IsFailure)
        {
            return copy.ToResult();
        }

        if (!await AptOfflineInstall.AreRegularFiles(privileged, [.. files.Select(file => $"{directory}/{file.Name}")], cancellationToken).ConfigureAwait(false))
        {
            return Result.Error("Every private copy must be a regular file.");
        }

        foreach (var (name, content) in files)
        {
            if (!await HasDigest(privileged, $"{directory}/{name}", Convert.ToHexStringLower(SHA256.HashData(content.Span)), cancellationToken).ConfigureAwait(false))
            {
                return Result.Error($"The private copy of {name} does not have the verified content.");
            }
        }

        return Result.Ok();
    }
}
