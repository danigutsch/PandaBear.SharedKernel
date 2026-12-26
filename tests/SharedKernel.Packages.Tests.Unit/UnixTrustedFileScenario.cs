using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>A repository with one file that <see cref="UnixTrustedFile"/> reads.</summary>
[SupportedOSPlatform("linux")]
internal sealed class UnixTrustedFileScenario : IDisposable
{
    /// <summary>The path of the file in the repository.</summary>
    public const string Name = "one/two/file";

    /// <summary>What happens with the file.</summary>
    public const string Use = "Root reads it";

    private readonly TemporaryDirectory _repository = new();

    /// <summary>Writes the file.</summary>
    public UnixTrustedFileScenario()
    {
        ConfigurationRepository.Write(_repository.Path, Name, "content"u8.ToArray());
    }

    /// <summary>Gets the root of the repository.</summary>
    public string Root => _repository.Path;

    /// <summary>Gets the absolute path of the file.</summary>
    public string FilePath => PathOf(Name);

    /// <summary>Returns the absolute path of a name in the repository.</summary>
    public string PathOf(string path) => Path.Combine(_repository.Path, path);

    /// <summary>Lets others do what <paramref name="mode"/> says with a file or a directory.</summary>
    public void Allow(string path, UnixFileMode mode) => File.SetUnixFileMode(PathOf(path), File.GetUnixFileMode(PathOf(path)) | mode);

    /// <summary>Reads the file as text, or returns <see langword="null"/> when it is larger than the limit.</summary>
    public async Task<string?> Read(int limit = 7)
    {
        var content = await UnixTrustedFile.Read(Root, RepositoryPath.Parse(Name), Use, limit, TestContext.Current.CancellationToken);
        return content is null ? null : System.Text.Encoding.UTF8.GetString(content);
    }

    /// <inheritdoc />
    public void Dispose() => _repository.Dispose();
}
