using System.Runtime.Versioning;

namespace SharedKernel.Packages.Tool.Tests.Component;

/// <summary>A repository with one setup command, and a home directory whose scripts the tool really runs. It finds no other program.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class SetupCommandsHost : IDisposable
{
    private readonly TemporaryDirectory _home = new();
    private readonly TemporaryDirectory _repository = PackagesToolHarness.CreateRepository(
        """
        {"version":1,"packages":{},"setup":{"commands":[{"name":"toolchain","phase":"beforePackages",
        "unless":{"program":"~/bin/check","arguments":["~","$HOME"],"outputStartsWith":"~ $HOME"},"run":{"program":"~/bin/install","arguments":["--profile","two words"]}}]}}
        """);

    /// <summary>Creates the host with an installer whose script is <paramref name="installer"/>.</summary>
    public SetupCommandsHost(string installer)
    {
        FakeExecutable.WriteScript(Path.Combine(_home.Path, "bin", "check"), "test -f installed && echo \"$1 $2\"\n");
        FakeExecutable.WriteScript(Path.Combine(_home.Path, "bin", "install"), installer);
    }

    /// <summary>Gets the path of the file that the installer creates.</summary>
    public string Installed => Path.Combine(_home.Path, "installed");

    /// <summary>Runs the tool with <paramref name="arguments"/>.</summary>
    public async Task<(int ExitCode, string Output, string Error)> Run(params string[] arguments) => await PackagesToolHarness.RunOn(
        _repository.Path,
        new PackageHost(new ExecutableMap(PackagesToolHarness.ResolveNone), new BoundedProcessRunner(), new SystemProcessRunner(), _home.Path) { Platform = "linux-x64", IsElevated = false },
        arguments);

    /// <inheritdoc />
    public void Dispose()
    {
        _home.Dispose();
        _repository.Dispose();
    }
}
