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
        var status = await Status(observer, cancellationToken).ConfigureAwait(false);
        return status.IsSuccess && status.Value.TrimEnd('\n') == DeclaredStatus
            && await VerifiedCopies.HasDigest(observer, Path, Digest, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reports whether something exists at the path whose content is another one or cannot be read. It needs no privilege.</summary>
    public async Task<bool> ReplacesOther(IProcessRunner observer, CancellationToken cancellationToken)
    {
        var status = await Status(observer, cancellationToken).ConfigureAwait(false);
        return status.IsSuccess && !await VerifiedCopies.HasDigest(observer, Path, Digest, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Installs the files in order from verified private copies.</summary>
    public static async Task<Result> Install(IProcessRunner privileged, IReadOnlyList<SystemFile> files, CancellationToken cancellationToken) =>
        await VerifiedCopies.Use(
            privileged,
            [.. files.Select(static file => (file.Name, file.Content))],
            async (directory, token) => await InstallCopies(privileged, files, directory, token).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

    private string Name => System.IO.Path.GetFileName(Path);

    private static async Task<Result> InstallCopies(IProcessRunner privileged, IReadOnlyList<SystemFile> files, string directory, CancellationToken cancellationToken)
    {
        foreach (var file in files)
        {
            var installed = await AptBootstrap.Command(
                privileged,
                "install",
                ["-D", "--no-target-directory", "--owner=root", "--group=root", "--mode=0644", "--", $"{directory}/{file.Name}", file.Path],
                cancellationToken).ConfigureAwait(false);
            if (installed.IsFailure)
            {
                return installed.ToResult();
            }
        }

        return Result.Ok();
    }

    private async Task<Result<string>> Status(IProcessRunner observer, CancellationToken cancellationToken) =>
        await AptBootstrap.Command(observer, "stat", ["--format=%u:%g:%f", "--", Path], cancellationToken).ConfigureAwait(false);
}
