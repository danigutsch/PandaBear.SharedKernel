using System.Security.Cryptography;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>A file that root owns and that everyone can read, with its declared content.</summary>
/// <param name="Path">The absolute installed path.</param>
/// <param name="Content">The declared content.</param>
internal sealed record SystemFile(string Path, ReadOnlyMemory<byte> Content)
{
    // Owner root, group root, a regular file with the mode 0644, as stat prints it.
    private const string DeclaredStatus = "0:0:81a4";

    private string Digest { get; } = Convert.ToHexStringLower(SHA256.HashData(Content.Span));

    /// <summary>Reports whether the declared content has the digest <paramref name="sha256"/>.</summary>
    public bool HasDigest(string sha256) => string.Equals(Digest, sha256, StringComparison.OrdinalIgnoreCase);

    /// <summary>Reports whether the installed file has the declared content, owner, and mode. It needs no privilege.</summary>
    public async Task<bool> IsInstalled(IProcessRunner observer, CancellationToken cancellationToken)
    {
        // WHY: Check the mode first: a key that only root can read is unreadable for this caller and for apt's own account.
        var status = await AptBootstrap.Command(observer, "stat", ["--format=%u:%g:%f", "--", Path], cancellationToken).ConfigureAwait(false);
        return status.IsSuccess && status.Value.TrimEnd('\n') == DeclaredStatus
            && await HasContent(observer, Path, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Installs the files in order. Root copies them into its own private directory and checks the copies against the
    /// declared content, so a program of the same account cannot exchange a file between the check and the installation.
    /// </summary>
    public static async Task<Result> Install(IProcessRunner privileged, IReadOnlyList<SystemFile> files, CancellationToken cancellationToken)
    {
        var staging = Directory.CreateTempSubdirectory("sharedkernel-packages-");
        try
        {
            foreach (var file in files)
            {
                await File.WriteAllBytesAsync(System.IO.Path.Combine(staging.FullName, file.Name), file.Content, cancellationToken).ConfigureAwait(false);
            }

            return await AptPrivateDirectory.Run(
                privileged,
                async (directory, token) => await InstallCopies(privileged, files, staging.FullName, directory, token).ConfigureAwait(false),
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            staging.Delete(recursive: true);
        }
    }

    private string Name => System.IO.Path.GetFileName(Path);

    private static async Task<Result> InstallCopies(
        IProcessRunner privileged, IReadOnlyList<SystemFile> files, string staging, string directory, CancellationToken cancellationToken)
    {
        var sources = files.Select(file => System.IO.Path.Combine(staging, file.Name));
        var copy = await AptBootstrap.Command(
            privileged, "cp", ["--no-dereference", "--target-directory=" + directory, "--", .. sources], cancellationToken).ConfigureAwait(false);
        if (copy.IsFailure)
        {
            return copy.ToResult();
        }

        foreach (var file in files)
        {
            var verified = $"{directory}/{file.Name}";
            if (!await file.HasContent(privileged, verified, cancellationToken).ConfigureAwait(false))
            {
                return Result.Error($"The private copy of {file.Path} does not have the declared content.");
            }

            var installed = await AptBootstrap.Command(
                privileged,
                "install",
                ["-D", "--no-target-directory", "--owner=root", "--group=root", "--mode=0644", "--", verified, file.Path],
                cancellationToken).ConfigureAwait(false);
            if (installed.IsFailure)
            {
                return installed.ToResult();
            }
        }

        return Result.Ok();
    }

    private async Task<bool> HasContent(IProcessRunner runner, string path, CancellationToken cancellationToken)
    {
        var digest = await AptBootstrap.Command(runner, "sha256sum", ["--", path], cancellationToken).ConfigureAwait(false);
        return digest.IsSuccess && digest.Value.TrimEnd('\n') == $"{Digest}  {path}";
    }
}
