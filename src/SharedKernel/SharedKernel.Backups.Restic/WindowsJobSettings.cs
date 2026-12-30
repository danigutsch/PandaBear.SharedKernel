using System.Security.Cryptography;
using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>Creates and reads the settings of the job, which count only with the digest that the task names.</summary>
internal static class WindowsJobSettings
{
    private const int MaxBytes = 1024 * 1024;

    /// <summary>Returns the job of a declaration.</summary>
    /// <exception cref="InvalidOperationException">A path of the declaration still starts with <c>~</c>.</exception>
    public static WindowsJobDocument Create(WindowsTaskDeclaration declaration, ApprovedFile restic)
    {
        declaration.RequireAbsolutePaths();
        return new(
            1, restic.Path, restic.Sha256, declaration.Repository, declaration.Account, declaration.CredentialFile, declaration.Root,
            [.. declaration.Excludes ?? [], .. declaration.Vault is null ? [] : WindowsCredentialFile.Companions(declaration.CredentialFile).Select(WindowsJob.Literal)],
            declaration.ExcludeCloudFiles, declaration.KeptLogs);
    }

    /// <summary>Reads the approved settings.</summary>
    /// <param name="files">The installed files.</param>
    /// <param name="settings">The settings, with the digest that the task names.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The job.</returns>
    /// <exception cref="InvalidOperationException">The file is not trusted or not the approved one, or its content is not a job.</exception>
    public static async Task<WindowsJobDocument> Read(IWindowsFiles files, ApprovedFile settings, CancellationToken cancellationToken)
    {
        using var stream = await files.Hold(settings, cancellationToken).ConfigureAwait(false);
        var content = await BoundedReader.ReadToEnd(stream, MaxBytes, cancellationToken).ConfigureAwait(false);
        if (content is null || !Convert.ToHexString(SHA256.HashData(content)).Equals(settings.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw Invalid();
        }

        try
        {
            return JsonSerializer.Deserialize(content, BackupsJsonContext.Default.WindowsJobDocument) is { Version: 1 } job ? job : throw Invalid();
        }
        catch (JsonException)
        {
            throw Invalid();
        }
    }

    private static InvalidOperationException Invalid() => new("The settings of the job are not the approved ones.");
}
