using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>A home directory that holds what the GitHub App stores below it.</summary>
internal sealed class TemporaryHome : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    /// <summary>Gets the home directory.</summary>
    public string Path => _directory.Path;

    /// <summary>Returns a path below the home directory.</summary>
    public string Below(params ReadOnlySpan<string> parts) => System.IO.Path.Combine([Path, .. parts]);

    /// <summary>Stores credentials in <paramref name="directory"/>.</summary>
    public static CredentialFiles Install(string directory)
    {
        var files = new CredentialFiles(directory);
        files.Install(new AppCredentials(11, 22), TestKeys.PrivatePem, overwrite: false);
        return files;
    }

    /// <summary>Writes an owner-only token file in an owner-only directory, last written at <paramref name="written"/>, and returns its path.</summary>
    [UnsupportedOSPlatform("windows")]
    public string WriteToken(DateTimeOffset written)
    {
        var path = Below("store", "token");
        TokenFilePath.Prepare(path, Path);
        TokenFile.Write(path, "ghs_token");
        File.SetLastWriteTimeUtc(path, written.UtcDateTime);
        return path;
    }

    /// <summary>Writes <paramref name="json"/> as the token settings and returns their path.</summary>
    public async Task<string> WriteSettings(string json, CancellationToken ct)
    {
        var path = Below("token.json");
        await File.WriteAllTextAsync(path, json, ct);
        return path;
    }

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
