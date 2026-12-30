using System.IO.Compression;
using System.Security.Cryptography;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// A repository with the generated tool bootstrap, a pin, and a CI tool package, whose fake <c>curl</c> serves that
/// package and whose fake <c>dotnet</c> records its arguments.
/// </summary>
internal sealed class ToolBootstrapScope : IDisposable
{
    /// <summary>The package file of the CI tool.</summary>
    public const string Package = "PandaBear.SharedKernel.CI.Tool.1.2.3-alpha.4.1.nupkg";

    /// <summary>The generated script.</summary>
    public const string Script = "scripts/bootstrap-tools.sh";

    private const string Configuration = """
        {
          "version": 1,
          "baseline": { "repositoryName": "application", "files": [{ "path": "scripts/bootstrap-tools.sh", "profile": "tool-bootstrap" }] }
        }
        """;

    private static readonly string[] Programs = ["awk", "cat", "cp", "dirname", "jq", "mktemp", "rm", "sha256sum", "shasum", "tr", "unzip"];
    private static readonly string[] ProgramDirectories = ["/usr/bin/", "/bin/", "/opt/homebrew/bin/", "/usr/local/bin/"];

    private readonly TemporaryRepoConfigWorkspace _workspace = BaselineTestOperations.CreateWorkspace(Configuration);

    /// <summary>Writes the script, the package, the pin, and the fake programs.</summary>
    public static async Task<ToolBootstrapScope> Create()
    {
        var scope = new ToolBootstrapScope();
        var applied = await BaselineTestOperations.Run(scope._workspace, "apply", force: true);
        applied.ExitCode.ShouldBe(0, applied.Error);
        scope._workspace.WriteFile("content/tools/net11.0/any/SharedKernel.CI.Tool.dll", "fixture");
        await ZipFile.CreateFromDirectoryAsync(scope.PathFor("content"), scope.PathFor("served.nupkg"), TestContext.Current.CancellationToken);
        scope.WritePin(Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(scope.PathFor("served.nupkg"), TestContext.Current.CancellationToken))));
        Directory.CreateDirectory(scope.PathFor("tmp"));
        Directory.CreateDirectory(scope.PathFor("home"));
        scope.WriteExecutable("fakes/dotnet", """
            #!/bin/sh
            [ "$2" != '[diagram]' ] || exit "$FAKE_PROBE_EXIT"
            printf '%s\n' "$@" > "$FAKE_LOG.dotnet"
            exit "$FAKE_EXIT"
            """);
        scope.WriteExecutable("fakes/curl", """
            #!/bin/sh
            printf '%s\n' "$*" > "$FAKE_LOG.curl"
            while [ "$#" -gt 0 ]; do
                [ "$1" != --output ] || output=$2
                shift
            done
            exec cp "$FAKE_PACKAGE" "$output"
            """);
        return scope;
    }

    /// <summary>Gets the repository root as the script sees it, without the symbolic link of the temporary directory of macOS.</summary>
    public string Root => OperatingSystem.IsMacOS() && _workspace.RootPath.StartsWith("/var/", StringComparison.Ordinal) ? "/private" + _workspace.RootPath : _workspace.RootPath;

    /// <summary>Returns the absolute path inside the workspace.</summary>
    public string PathFor(string path) => Path.Combine(_workspace.RootPath, path);

    /// <summary>Reports whether the file exists in the workspace.</summary>
    public bool FileExists(string path) => _workspace.FileExists(path);

    /// <summary>Returns the arguments of the only <c>dotnet</c> run.</summary>
    public string[] DotnetArguments() => _workspace.ReadFile("log.dotnet").TrimEnd('\n').Split('\n');

    /// <summary>Returns the arguments of the only download.</summary>
    public string Download() => _workspace.ReadFile("log.curl");

    /// <summary>Copies the package into the default feed.</summary>
    public void FillFeed()
    {
        Directory.CreateDirectory(PathFor("bin/sharedkernel-feed"));
        File.Copy(PathFor("served.nupkg"), PathFor("bin/sharedkernel-feed/" + Package));
    }

    /// <summary>Writes a pin whose CI tool package has the hash <paramref name="sha256"/>.</summary>
    public void WritePin(string sha256, string version = "1.2.3-alpha.4.1", string repository = "owner/library") =>
        _workspace.WriteFile(".config/sharedkernel-candidate.json", $$"""
            { "libraryRepository": "{{repository}}", "packageVersion": "{{version}}", "packageSha256": { "{{Package}}": "{{sha256}}" } }
            """);

    /// <summary>Moves the fake <c>dotnet</c> from the path to the home directory.</summary>
    public void MoveDotnetHome()
    {
        Directory.CreateDirectory(PathFor("home/.dotnet"));
        File.Move(PathFor("fakes/dotnet"), PathFor("home/.dotnet/dotnet"));
    }

    /// <summary>Adds a <c>dotnet</c> that runs the tool to the home directory, while the one on the path cannot.</summary>
    public void AddWorkingDotnetAtHome()
    {
        var content = _workspace.ReadFile("fakes/dotnet");
        WriteExecutable("home/.dotnet/dotnet", content.Replace("$FAKE_PROBE_EXIT", "0", StringComparison.Ordinal));
    }

    /// <summary>Deletes the fake <c>dotnet</c>.</summary>
    public void DeleteDotnet() => File.Delete(PathFor("fakes/dotnet"));

    /// <summary>Runs the script. Only the fakes and the programs of the system directories are on its path.</summary>
    public async Task<TestProcessResult> Run(string[] arguments, CancellationToken ct, int toolExitCode = 0, int probeExitCode = 0, bool withHome = true)
    {
        // WHY: The SDK of the machine can be in a system directory, where it would hide that the fake is missing.
        foreach (var program in Programs)
        {
            var source = ProgramDirectories.Select(directory => directory + program).FirstOrDefault(File.Exists);
            if (source is not null && !File.Exists(PathFor("fakes/" + program)))
            {
                File.CreateSymbolicLink(PathFor("fakes/" + program), source);
            }
        }

        return await TestProcess.Run("/bin/sh", _workspace.RootPath, [PathFor(Script), .. arguments], ct, new Dictionary<string, string?>
        {
            ["PATH"] = PathFor("fakes"),
            ["HOME"] = withHome ? PathFor("home") : null,
            ["TMPDIR"] = PathFor("tmp"),
            ["DOTNET_ROOT"] = null,
            ["FAKE_LOG"] = PathFor("log"),
            ["FAKE_PACKAGE"] = PathFor("served.nupkg"),
            ["FAKE_PROBE_EXIT"] = probeExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["FAKE_EXIT"] = toolExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
    }

    /// <inheritdoc />
    public void Dispose() => _workspace.Dispose();

    private void WriteExecutable(string path, string content)
    {
        _workspace.WriteFile(path, content);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(PathFor(path), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
