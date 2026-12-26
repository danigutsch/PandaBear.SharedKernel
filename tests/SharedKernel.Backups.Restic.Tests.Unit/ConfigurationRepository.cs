namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>A throwaway repository that holds only the configuration.</summary>
internal sealed class ConfigurationRepository : IDisposable
{
    private readonly TemporaryDirectory _root = new();

    /// <summary>Writes a configuration and reads it.</summary>
    public async Task<BackupsConfiguration> Read(string json)
    {
        var path = Path.Join(_root.Path, BackupsConfiguration.RelativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, json, TestContext.Current.CancellationToken);
        return await BackupsConfiguration.Read(_root.Path, TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public void Dispose() => _root.Dispose();
}
