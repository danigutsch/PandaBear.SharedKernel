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

    /// <summary>Reads the section of a Windows task whose root and credential file are both <paramref name="path"/>.</summary>
    public async Task<BackupsConfiguration> ReadTaskAt(string section, string path)
    {
        var task = System.Text.Json.Nodes.JsonNode.Parse(section)!.AsObject();
        task["root"] = path;
        task["credentialFile"] = path;
        return await Read($$"""{ "version": 1, "windowsTask": {{task.ToJsonString(System.Text.Json.JsonSerializerOptions.Web)}} }""");
    }
}
