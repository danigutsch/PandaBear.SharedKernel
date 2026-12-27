namespace SharedKernel.Android.Tests.Unit;

/// <summary>A home directory into which apps wrote exports.</summary>
internal sealed class ExportDirectory : IDisposable
{
    private readonly TemporaryDirectory _home = new();

    /// <summary>Gets the home directory.</summary>
    public string Path => _home.Path;

    /// <summary>Adds an export.</summary>
    public void Add(string name, string content, DateTime written)
    {
        var path = System.IO.Path.Combine(_home.Path, "Sync/phone", name);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        File.SetLastWriteTimeUtc(path, written);
    }

    /// <inheritdoc />
    public void Dispose() => _home.Dispose();
}
