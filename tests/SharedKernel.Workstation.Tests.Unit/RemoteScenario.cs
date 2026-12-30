using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>
/// A committed profile of a machine, and a machine whose home directory is a temporary directory. The SSH client is a script that runs the command
/// with the real shell of the system.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal sealed class RemoteScenario : IDisposable
{
    /// <summary>The path of the profile in the repository.</summary>
    public const string Profile = "profiles/example box";

    /// <summary>The directory of the files on the machine.</summary>
    public const string Directory = "machine files/it's";

    private readonly TemporaryGitRepository _repository = new();
    private readonly TemporaryDirectory _machine = new();
    private readonly TemporaryDirectory _client = new();

    private RemoteScenario()
    {
    }

    /// <summary>Gets the home directory on the machine.</summary>
    public string Home => _machine.Path;

    /// <summary>Gets the directory of the profile.</summary>
    public string Root => Path.Join(_repository.RootPath, Profile);

    /// <summary>Gets the arguments of each connection, one in a line, without the command.</summary>
    public string[] Options => File.ReadAllLines(Path.Join(_client.Path, "options"));

    /// <summary>Gets the files and directories that a connection left in the temporary directory of the machine.</summary>
    public string[] Leftovers => System.IO.Directory.GetFileSystemEntries(System.IO.Directory.CreateDirectory(Path.Join(_client.Path, "tmp")).FullName);

    /// <summary>Creates a machine that has nothing, and a profile whose files are committed.</summary>
    public static async Task<RemoteScenario> Create()
    {
        RemoteScenario scenario = new();
        FakeExecutable.WriteScript(Path.Join(scenario._client.Path, "ssh"), $$"""
            directory={{FakeExecutable.Quote(scenario._client.Path)}}
            [ ! -f "${directory}/offline" ] || { echo "ssh: no route" >&2; exit 255; }
            while [ "$#" -gt 1 ]; do printf '%s\n' "$1" >> "${directory}/options"; shift; done
            mkdir -p "${directory}/tmp"
            HOME={{FakeExecutable.Quote(scenario.Home)}} TMPDIR="${directory}/tmp"
            export HOME TMPDIR
            [ ! -f "${directory}/profile" ] || . "${directory}/profile"
            [ ! -f "${directory}/cut" ] || { head -c 1536 | /bin/sh -c "$1"; exit "$?"; }
            exec /bin/sh -c "$1"

            """);
        var repository = scenario._repository;
        await repository.Initialize(TestContext.Current.CancellationToken);
        repository.WriteText("unrelated.txt", "stays here\n");
        repository.WriteText("scripts/bootstrap-dotnet.sh", """
            [ "$1" = --install-dir ] || exit 9
            [ -f global.json ] || exit 9
            [ ! -f "$2/sdk/1.2.3/dotnet.dll" ] || exit 0
            [ "${3:-}" = --install ] || { echo "the SDK is missing" >&2; exit 1; }
            mkdir -p "$2/sdk/1.2.3" && : > "$2/sdk/1.2.3/dotnet.dll"

            """);
        repository.WriteText("scripts/bootstrap-tools.sh", """
            [ "$1" = --root ] || exit 9
            tools=${HOME}/.dotnet/tools
            ! cmp -s "$2/pin" "${tools}/pin" || exit 0
            [ "${3:-}" = --install ] || { echo "workstation: another version"; exit 1; }
            [ "$4 $5" = "--feed ../feed" ] || exit 9
            mkdir -p "${tools}" "$5" && cp "$2/workstation" "${tools}/workstation" && chmod 700 "${tools}/workstation" && cp "$2/pin" "${tools}/pin"

            """);
        await repository.Commit("global.json", """{ "sdk": { "version": "1.2.3" } }""" + "\n", "chore: base", TestContext.Current.CancellationToken);
        scenario.WriteProfile(".config/sharedkernel-workstation.json", $$"""{ "version": 1, "remote": { "host": "example-box", "directory": "{{Directory}}" } }""");
        scenario.WriteProfile("workstation", """
            #!/bin/sh
            [ "$1 $2 $3 $4" = "converge plan --root profiles/example box" ] && [ "${DOTNET_ROOT}" = "${HOME}/.dotnet" ] || exit 9
            [ ! -f "${HOME}/differs" ] || { echo "home-files: would write .zshrc"; exit 1; }
            echo "home-files: nothing to change"
            [ ! -f "${HOME}/partial" ] || echo "ufw: not run by converge" >&2
            [ ! -f "${HOME}/blocked" ] || { echo "engine-local: no socket" >&2; exit 2; }

            """);
        await scenario.Commit("pin", "1");
        return scenario;
    }

    /// <summary>Writes a file of the profile without a commit.</summary>
    public void WriteProfile(string path, string content) => _repository.WriteText($"{Profile}/{path}", content);

    /// <summary>Writes a file of the profile and commits everything.</summary>
    public async Task Commit(string path, string content)
    {
        WriteProfile(path, content);
        await _repository.RunGit(["add", "--all"], TestContext.Current.CancellationToken);
        await _repository.RunGit(["commit", "--quiet", "--message", "chore: profile"], TestContext.Current.CancellationToken);
    }

    /// <summary>Commits a symbolic link in the profile.</summary>
    public async Task CommitLink()
    {
        File.CreateSymbolicLink(Path.Join(Root, "link"), "pin");
        await Commit("pin", "2");
    }

    /// <summary>Makes every connection fail.</summary>
    public void GoOffline() => File.WriteAllText(Path.Join(_client.Path, "offline"), string.Empty);

    /// <summary>Makes every connection lose the end of what it sends.</summary>
    public void CutInput() => File.WriteAllText(Path.Join(_client.Path, "cut"), string.Empty);

    /// <summary>Sets what a start file of the login shell runs before each command.</summary>
    public void UseShellProfile(string script) => File.WriteAllText(Path.Join(_client.Path, "profile"), script);

    /// <summary>Writes a file below the home directory of the machine.</summary>
    public void WriteHome(string path, string content)
    {
        var file = Path.Join(Home, path);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    /// <summary>Runs Git in the repository of the profile.</summary>
    public async Task Git(params string[] arguments) => await _repository.RunGit(arguments, TestContext.Current.CancellationToken);

    /// <summary>Returns a path of the files on the machine.</summary>
    public string Installed(string path) => Path.Join(Home, Directory, path);

    /// <summary>Creates the steps.</summary>
    public async Task<RemoteSteps> Steps()
    {
        var configuration = await WorkstationConfiguration.Read(Root, TestContext.Current.CancellationToken);
        return await RemoteSteps.Create(configuration, FilePaths.ResolveLinks(Root), Client(), TestContext.Current.CancellationToken);
    }

    /// <summary>Runs the steps.</summary>
    public async Task<(ConvergenceReport Report, IReadOnlyList<string> Notes)> Run(bool apply)
    {
        var steps = await Steps();
        var report = await new ConvergenceRun(steps.Steps).Run(apply, cancellationToken: TestContext.Current.CancellationToken);
        return (report, steps.Notes);
    }

    /// <summary>Returns the computer that connects to the machine.</summary>
    public WorkstationHost Client() => new()
    {
        Observer = ScriptedProcessRunner.Answering(static run => throw new InvalidOperationException($"The host got {run.FileName}.")),
        Changer = ScriptedProcessRunner.Answering(static run => throw new InvalidOperationException($"The host got {run.FileName}.")),
        IsLinux = true,
        IsWindows = false,
        IsElevated = false,
        Home = _client.Path,
        Account = "example",
        RuntimeDirectory = null,
        OpenPowerStore = static _ => throw new InvalidOperationException("The host has no power schemes."),
        FindPodman = static () => null,
        FindSsh = () => Path.Join(_client.Path, "ssh"),
    };

    /// <inheritdoc />
    public void Dispose()
    {
        _repository.Dispose();
        _machine.Dispose();
        _client.Dispose();
    }
}
