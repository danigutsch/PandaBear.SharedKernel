using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using ProcessorArchitecture = System.Runtime.InteropServices.Architecture;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// A scaffolded repository with fake <c>dotnet</c>, <c>curl</c> and release metadata that runs the generated shell or
/// PowerShell SDK bootstrap against a pinned <c>global.json</c>, with an emulated platform.
/// </summary>
internal sealed class SdkBootstrapScope : IDisposable
{
    /// <summary>The SDK version that the fixture pins.</summary>
    public const string Version = "10.0.303";

    private const string ListedSdk = "10.0.303 [fixture]";
    private const string HostScript = "#!/bin/sh\nprintf '%s\\n' '" + ListedSdk + "'\n";
    private const UnixFileMode Executable = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly TemporaryRepoConfigWorkspace _workspace;
    private readonly bool _powershell;
    private readonly PowerShellPlatform _platform;
    private readonly string _archiveName;

    private SdkBootstrapScope(TemporaryRepoConfigWorkspace workspace, bool powershell, PowerShellPlatform platform)
    {
        _workspace = workspace;
        _powershell = powershell;
        _platform = platform;
        Rid = $"{Moniker(platform)}-{ArchitectureMoniker()}";
        _archiveName = platform == PowerShellPlatform.Windows ? "sdk.zip" : "sdk.tar.gz";
        Extension = platform == PowerShellPlatform.Windows ? "zip" : "tar.gz";
    }

    /// <summary>Gets the runtime identifier that the script asks the release metadata for.</summary>
    public string Rid { get; }

    /// <summary>Gets the file extension of the archive that the platform uses.</summary>
    public string Extension { get; }

    /// <summary>Gets the path of the versioned directory under which the script installs by default.</summary>
    public static string DefaultParent => "bin/sharedkernel-dotnet/" + Version;

    /// <summary>Gets the workspace-relative directory in which the script installs by default.</summary>
    public string DefaultTarget => DefaultParent + "/" + Rid;

    /// <summary>Scaffolds the repository, writes the fixtures and builds the archive for the platform.</summary>
    public static async Task<SdkBootstrapScope> Create(bool powershell, PowerShellPlatform? platform = null)
    {
        var workspace = new TemporaryRepoConfigWorkspace();
        var scope = new SdkBootstrapScope(workspace, powershell, platform ?? (OperatingSystem.IsMacOS() ? PowerShellPlatform.MacOS : PowerShellPlatform.Linux));
        var creation = await NewTestOperations.Run(workspace, "--language", "dotnet", "--sdk-version", Version, "--feature", "global-json", "--feature", "sdk-bootstrap", "--force");
        creation.ExitCode.ShouldBe(0, creation.Error);
        scope.WriteFixtures();
        return scope;
    }

    /// <summary>Returns the absolute path inside the workspace.</summary>
    public string PathFor(string path) => Path.Combine(_workspace.RootPath, path);

    /// <summary>Reports whether the file exists in the workspace.</summary>
    public bool FileExists(string path) => _workspace.FileExists(path);

    /// <summary>Reports whether the directory exists in the workspace.</summary>
    public bool DirectoryExists(string path) => Directory.Exists(PathFor(path));

    /// <summary>Reads a workspace file.</summary>
    public string ReadFile(string path) => _workspace.ReadFile(path);

    /// <summary>Writes a workspace file.</summary>
    public void WriteFile(string path, string content) => _workspace.WriteFile(path, content);

    /// <summary>Makes the fake <c>dotnet</c> on the path report the version as an installed SDK.</summary>
    public void SetInstalledVersion(string version) => _workspace.WriteFile("sdks.txt", $"{version} [{PathFor("install/sdk")}]\n");

    /// <summary>Writes alternate.json, which pins SDK 10.0.304.</summary>
    public void WriteAlternateGlobalJson() => _workspace.WriteFile("alternate.json", """{"sdk":{"version":"10.0.304","rollForward":"disable"}}""");

    /// <summary>Replaces the SDK archive with content that is not an archive.</summary>
    public void CorruptArchive() => _workspace.WriteFile(_archiveName, "not an SDK archive");

    /// <summary>Replaces the archive by one whose payload lacks the SDK directory, and republishes matching metadata.</summary>
    public void UseArchiveWithoutSdk()
    {
        Directory.Delete(PathFor("payload/sdk"), recursive: true);
        WriteArchive();
        WriteMetadata();
    }

    /// <summary>Adds a fake <c>cp</c> that rejects <c>--update</c> with an argument, as older coreutils do.</summary>
    public void UseCopyWithoutUpdateArgument() =>
        WriteExecutable("bin/cp", """
            #!/usr/bin/env bash
            if [[ "$1" == "--help" ]]; then
                printf '%s\n' '  -u, --update  copy only newer source files'
                exit 0
            fi
            for argument in "$@"; do
                case "$argument" in
                    --update=*) echo "cp: option '--update' does not allow an argument" >&2; exit 1 ;;
                esac
            done
            exec /bin/cp "$@"
            """);

    /// <summary>Adds a fake <c>cp</c> that succeeds without copying.</summary>
    public void UseCopyThatCopiesNothing() => WriteExecutable("bin/cp", "#!/bin/sh\nexit 0\n");

    /// <summary>Writes the release metadata, optionally with another hash, archive URL, rid or without the SDK entry.</summary>
    public void WriteMetadata(string? hash = null, string? url = null, string? rid = null)
    {
        var archiveHash = hash ?? Convert.ToHexString(SHA512.HashData(File.ReadAllBytes(PathFor(_archiveName))));
        var name = $"dotnet-sdk-{rid ?? Rid}.{Extension}";
        var metadata = new
        {
            releases = new object[]
            {
                new { sdk = new { version = "10.0.304", files = Array.Empty<object>() } },
                new
                {
                    sdks = new[]
                    {
                        new
                        {
                            version = Version,
                            files = new[]
                            {
                                new
                                {
                                    name,
                                    rid = rid ?? Rid,
                                    url = url ?? $"https://builds.dotnet.microsoft.com/dotnet/Sdk/{Version}/dotnet-sdk-{Version}-{Rid}.{Extension}",
                                    hash = archiveHash,
                                },
                            },
                        },
                    },
                },
            },
        };
        _workspace.WriteFile("metadata.json", JsonSerializer.Serialize(metadata));
    }

    /// <summary>Runs the script with the fake tools first on the path and returns its process result.</summary>
    public async Task<TestProcessResult> Run(
        CancellationToken ct,
        bool install = false,
        string? globalJson = null,
        string? installDir = null,
        bool help = false,
        bool failDownloads = false,
        IReadOnlyDictionary<string, string?>? extra = null)
    {
        var environment = Environment(failDownloads);
        if (extra is not null)
        {
            foreach (var variable in extra)
            {
                environment[variable.Key] = variable.Value;
            }
        }

        if (_powershell)
        {
            environment["BOOTSTRAP_INSTALL"] = install ? "true" : "false";
            environment["BOOTSTRAP_HELP"] = help ? "true" : "false";
            environment["BOOTSTRAP_GLOBAL_JSON"] = globalJson is null ? string.Empty : PathFor(globalJson);
            environment["BOOTSTRAP_INSTALL_DIR"] = installDir is null ? string.Empty : PathFor(installDir);
            return await TestProcess.Run(PowerShell.Executable, _workspace.RootPath, ["-NoLogo", "-NoProfile", "-NonInteractive", "-File", PathFor("invoke.ps1")], ct, environment);
        }

        return await TestProcess.Run("bash", _workspace.RootPath, ShellArguments(install, globalJson, installDir, help), ct, environment);
    }

    /// <summary>Runs the shell script with the given arguments verbatim.</summary>
    public async Task<TestProcessResult> RunShell(CancellationToken ct, params string[] arguments) =>
        await TestProcess.Run("bash", _workspace.RootPath, [PathFor("scripts/bootstrap-dotnet.sh"), .. arguments], ct, Environment(failDownloads: false));

    /// <summary>Deletes the workspace.</summary>
    public void Dispose() => _workspace.Dispose();

    private List<string> ShellArguments(bool install, string? globalJson, string? installDir, bool help)
    {
        List<string> arguments = [PathFor("scripts/bootstrap-dotnet.sh")];
        if (install)
        {
            arguments.Add("--install");
        }

        if (help)
        {
            arguments.Add("--help");
        }

        if (globalJson is not null)
        {
            arguments.AddRange(["--global-json", PathFor(globalJson)]);
        }

        if (installDir is not null)
        {
            arguments.AddRange(["--install-dir", PathFor(installDir)]);
        }

        return arguments;
    }

    private static string Moniker(PowerShellPlatform platform) => platform switch
    {
        PowerShellPlatform.Windows => "win",
        PowerShellPlatform.MacOS => "osx",
        PowerShellPlatform.Linux => "linux",
        _ => throw new ArgumentOutOfRangeException(nameof(platform), platform, "Unknown PowerShell platform."),
    };

    private static string ArchitectureMoniker() => RuntimeInformation.OSArchitecture switch
    {
        ProcessorArchitecture.X64 => "x64",
        ProcessorArchitecture.Arm64 => "arm64",
        ProcessorArchitecture.Arm => "arm",
        _ => throw new PlatformNotSupportedException("Unsupported SDK fixture architecture."),
    };

    private static string UnameMachine() => RuntimeInformation.OSArchitecture switch
    {
        ProcessorArchitecture.X64 => "x86_64",
        ProcessorArchitecture.Arm64 => "arm64",
        _ => "armv7l",
    };

    private Dictionary<string, string?> Environment(bool failDownloads)
    {
        var environment = new Dictionary<string, string?>
        {
            ["PATH"] = $"{PathFor("bin")}{Path.PathSeparator}{System.Environment.GetEnvironmentVariable("PATH")}",
            ["TMPDIR"] = PathFor("tmp"),
            ["FAKE_DOTNET_SDKS_FILE"] = PathFor("sdks.txt"),
            ["FAKE_WEB_LOG"] = PathFor("web.log"),
            ["FAKE_METADATA_FILE"] = PathFor("metadata.json"),
            ["FAKE_ARCHIVE_FILE"] = PathFor(_archiveName),
            ["FAKE_WEB_FAIL"] = failDownloads ? "true" : "false",
            ["FAKE_UNAME_S"] = _platform switch { PowerShellPlatform.Windows => "MINGW64_NT-10.0", PowerShellPlatform.MacOS => "Darwin", _ => "Linux" },
            ["FAKE_UNAME_M"] = UnameMachine(),
            ["FAKE_LDD"] = "ldd (fixture glibc)",
            ["BOOTSTRAP_SUBJECT"] = PathFor("scripts/bootstrap-dotnet.ps1"),
            ["FAKE_PS_PLATFORM"] = _platform.ToString(),
        };
        foreach (var variable in System.Environment.GetEnvironmentVariables().Keys.Cast<string>()
                     .Where(static name => name.StartsWith("DOTNET_ROOT", StringComparison.Ordinal)))
        {
            // WORKAROUND: the SDK that runs the tests exports DOTNET_ROOT_<ARCH> for its children. A framework-dependent pwsh,
            // as in the devcontainer image, then looks for its runtime in the pinned SDK directory instead of its own installation.
            environment[variable] = null;
        }

        return environment;
    }

    private void WriteFixtures()
    {
        _workspace.WriteFile("sdks.txt", string.Empty);
        Directory.CreateDirectory(PathFor("tmp"));
        _workspace.WriteFile("payload/sdk/10.0.303/dotnet.dll", "fixture");
        _workspace.WriteFile("install/dotnet", "existing host");
        _workspace.WriteFile("install/sdk/10.0.302/marker", "old sdk");
        WriteExecutable("payload/dotnet", HostScript);
        WriteExecutable("payload/dotnet.exe", HostScript);
        WriteExecutable("bin/dotnet", "#!/usr/bin/env bash\ncat \"$FAKE_DOTNET_SDKS_FILE\"\n");
        WriteExecutable("bin/uname", """
            #!/bin/sh
            case "$1" in
                -s) printf '%s\n' "$FAKE_UNAME_S" ;;
                -m) printf '%s\n' "$FAKE_UNAME_M" ;;
                *) exit 1 ;;
            esac
            """);
        WriteExecutable("bin/ldd", "#!/bin/sh\nprintf '%s\\n' \"$FAKE_LDD\"\n");
        WriteExecutable("bin/curl", """
            #!/usr/bin/env bash
            set -euo pipefail
            output=""
            url=""
            printf '%s\n' "$*" >> "$FAKE_WEB_LOG.args"
            while [[ $# -gt 0 ]]; do
                case "$1" in
                    --output) shift; output="$1" ;;
                    https://*) url="$1" ;;
                esac
                shift
            done
            printf '%s\n' "$url" >> "$FAKE_WEB_LOG"
            if [[ "${FAKE_WEB_FAIL:-}" == "true" ]]; then
                echo "curl: (22) The requested URL returned error: 403" >&2
                exit 22
            fi
            case "$url" in
                https://builds.dotnet.microsoft.com/dotnet/release-metadata/*) /bin/cp "$FAKE_METADATA_FILE" "$output" ;;
                https://builds.dotnet.microsoft.com/dotnet/Sdk/*) /bin/cp "$FAKE_ARCHIVE_FILE" "$output" ;;
                *) exit 65 ;;
            esac
            """);
        _workspace.WriteFile("invoke.ps1", """
            $ErrorActionPreference = "Stop"
            foreach ($platform in "Windows", "MacOS", "Linux") {
                Set-Variable -Name "Is$platform" -Value ($env:FAKE_PS_PLATFORM -eq $platform) -Force -Scope Global
            }
            function global:Copy-Item {
                param([string]$Path, [string]$Destination)
                if ($env:FAKE_COPY_NOTHING -ne "true") { Microsoft.PowerShell.Management\Copy-Item -Path $Path -Destination $Destination }
            }
            function global:Invoke-WebRequest {
                param([uri]$Uri, [string]$OutFile, [switch]$UseBasicParsing, [int]$MaximumRedirection, [int]$TimeoutSec)
                $null = $UseBasicParsing
                Add-Content -Path $env:FAKE_WEB_LOG -Value $Uri.AbsoluteUri
                Add-Content -Path "$($env:FAKE_WEB_LOG).args" -Value "redirects=$MaximumRedirection timeout=$TimeoutSec"
                if ($env:FAKE_WEB_FAIL -eq "true") { throw "403 (Forbidden)" }
                if ($Uri.Host -eq "builds.dotnet.microsoft.com" -and $Uri.AbsolutePath.StartsWith("/dotnet/release-metadata/")) {
                    [System.IO.File]::Copy($env:FAKE_METADATA_FILE, $OutFile, $true)
                    if ($env:FAKE_WEB_OVERSIZE -eq "true") {
                        $stream = [System.IO.File]::OpenWrite($OutFile)
                        $stream.SetLength(16777217)
                        $stream.Dispose()
                    }
                } elseif ($Uri.Host -eq "builds.dotnet.microsoft.com" -and $Uri.AbsolutePath.StartsWith("/dotnet/Sdk/")) {
                    [System.IO.File]::Copy($env:FAKE_ARCHIVE_FILE, $OutFile, $true)
                } else { throw "Unexpected URI: $Uri" }
            }
            $arguments = @{}
            if ($env:BOOTSTRAP_INSTALL -eq "true") { $arguments["Install"] = $true }
            if ($env:BOOTSTRAP_HELP -eq "true") { $arguments["Help"] = $true }
            if ($env:BOOTSTRAP_GLOBAL_JSON) { $arguments["GlobalJson"] = $env:BOOTSTRAP_GLOBAL_JSON }
            if ($env:BOOTSTRAP_INSTALL_DIR) { $arguments["InstallDir"] = $env:BOOTSTRAP_INSTALL_DIR }
            & $env:BOOTSTRAP_SUBJECT @arguments
            exit $LASTEXITCODE
            """);
        WriteArchive();
        WriteMetadata();
    }

    private void WriteArchive()
    {
        File.Delete(PathFor(_archiveName));
        if (_archiveName.EndsWith(".zip", StringComparison.Ordinal))
        {
            ZipFile.CreateFromDirectory(PathFor("payload"), PathFor(_archiveName));
            return;
        }

        using var archive = File.Create(PathFor(_archiveName));
        using var compressed = new GZipStream(archive, CompressionMode.Compress);
        TarFile.CreateFromDirectory(PathFor("payload"), compressed, includeBaseDirectory: false);
    }

    private void WriteExecutable(string path, string script)
    {
        _workspace.WriteFile(path, script.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n') + "\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(PathFor(path), Executable);
        }
    }
}
