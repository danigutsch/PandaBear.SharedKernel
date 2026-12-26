using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A private temporary directory whose content cannot be removed until the scenario ends.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class StuckScenario : IDisposable
{
    private const UnixFileMode ReadOnly = UnixFileMode.UserRead | UnixFileMode.UserExecute;

    private readonly HomeScenario _home = new();

    /// <summary>Gets the directory.</summary>
    public string Path { get; private set; } = string.Empty;

    /// <summary>Returns the permissions of an octal number.</summary>
    public static UnixFileMode Mode(string octal) => (UnixFileMode)Convert.ToInt32(octal, 8);

    /// <summary>Makes the content stick, and then does the work.</summary>
    public async Task<int> Use(Func<int> work) => await new ScratchDirectory(_home.Home).Use(async path =>
    {
        Path = path;
        var stuck = Directory.CreateDirectory(System.IO.Path.Join(path, "stuck"));
        await File.WriteAllTextAsync(System.IO.Path.Join(stuck.FullName, "file"), "text", TestContext.Current.CancellationToken);
        stuck.UnixFileMode = ReadOnly;
        return work();
    });

    /// <inheritdoc />
    public void Dispose()
    {
        File.SetUnixFileMode(System.IO.Path.Join(Path, "stuck"), HomeFileModes.OwnerOnlyDirectory);
        _home.Dispose();
    }
}
