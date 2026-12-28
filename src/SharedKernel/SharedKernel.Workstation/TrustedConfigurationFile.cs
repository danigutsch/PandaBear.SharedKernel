using SharedKernel.IO;
using SharedKernel.Packages;

namespace SharedKernel.Workstation;

/// <summary>Reads the configuration with the check of the operating system for who can change it.</summary>
internal static class TrustedConfigurationFile
{
    /// <summary>Reads the file from the same open file that was checked.</summary>
    /// <param name="root">The absolute root, with its symbolic links resolved by the caller.</param>
    /// <param name="path">The path of the file below the root.</param>
    /// <param name="limit">The most bytes that the file may have.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The content, or <see langword="null"/> when the file is larger than the limit.</returns>
    /// <exception cref="InvalidOperationException">Another account can change the file.</exception>
    /// <exception cref="IOException">The file or a directory is a link or cannot be read.</exception>
    /// <exception cref="PlatformNotSupportedException">The operating system is not Linux, macOS, or Windows.</exception>
    public static async Task<byte[]?> Read(string root, string path, int limit, CancellationToken cancellationToken)
    {
        var file = RepositoryPath.Parse(path);
        var use = $"{path} decides which programs run, what an elevated command does, or where a secret goes";
        return OperatingSystem.IsLinux() ? await TrustedSource.Read(root, file, use, limit, cancellationToken).ConfigureAwait(false)
            : OperatingSystem.IsMacOS() ? await UnixTrustedFile.Read(root, file, use, limit, cancellationToken).ConfigureAwait(false)
            : OperatingSystem.IsWindows() ? await WindowsTrustedSource.Read(root, path, limit, cancellationToken).ConfigureAwait(false)
            : throw new PlatformNotSupportedException("A trusted configuration needs Linux, macOS, or Windows.");
    }
}
