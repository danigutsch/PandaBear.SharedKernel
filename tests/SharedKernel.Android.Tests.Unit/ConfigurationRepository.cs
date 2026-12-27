namespace SharedKernel.Android.Tests.Unit;

/// <summary>A repository with a configuration.</summary>
internal sealed class ConfigurationRepository : IDisposable
{
    private readonly TemporaryDirectory _repository = new();

    /// <summary>Writes the configuration, unless it is <see langword="null"/>, and reads it.</summary>
    public async Task<PhoneConfiguration> Read(string? json)
    {
        if (json is not null)
        {
            var path = Path.Combine(_repository.Path, PhoneConfiguration.RelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, json, TestContext.Current.CancellationToken);
        }

        return await PhoneConfiguration.Read(_repository.Path, TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public void Dispose() => _repository.Dispose();
}
