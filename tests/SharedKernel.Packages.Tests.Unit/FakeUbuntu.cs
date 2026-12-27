using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>
/// An in-memory Ubuntu host behind a process runner: its files, package databases, Flatpak remotes, snap connections, and
/// mise tools. A program changes the host only as its real counterpart would, and nothing on the test machine.
/// </summary>
internal sealed class FakeUbuntu : IProcessRunner
{
    /// <summary>The directory that the elevated <c>mktemp</c> creates.</summary>
    public const string PrivateDirectory = "/var/tmp/apt-bootstrap.0123456789";

    /// <summary>The status of a regular file that root owns and everyone can read.</summary>
    public const string Declared = "0:0:81a4";

    /// <summary>The user ID of the current account.</summary>
    public const string Account = "1000";

    private readonly Dictionary<string, (string Status, byte[] Content)> _files = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _apt = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _mise = new(StringComparer.Ordinal);
    private readonly List<string> _commands = [];
    private readonly List<ProcessStartInfo> _runs = [];

    /// <summary>Creates a host with a release codename and without any package manager besides apt.</summary>
    public FakeUbuntu()
    {
        SetFile("/etc/os-release", "ID=ubuntu\nVERSION_CODENAME=\"example\"\n");
        SetFile("/usr/bin/sudo", "sudo", "0:0:89ed");
    }

    /// <summary>Gets every command line in order, with <c>sudo</c> written first for an elevated one.</summary>
    public IReadOnlyList<string> Commands => _commands;

    /// <summary>Gets the start information of every run.</summary>
    public IReadOnlyList<ProcessStartInfo> Runs => _runs;

    /// <summary>Gets the command lines of the programs that ran elevated.</summary>
    public IReadOnlyList<string> Elevated => [.. _commands.Where(static command => command.StartsWith("sudo /", StringComparison.Ordinal))];

    /// <summary>Gets or sets the text that a failing command line contains.</summary>
    public string? Failing { get; set; }

    /// <summary>Gets or sets the path of the index that a refresh creates.</summary>
    public string Index { get; set; } = "/var/lib/apt/lists/packages.example.com_apt_dists_example_InRelease";

    /// <summary>Gets or sets the package fields that <c>dpkg-deb</c> prints.</summary>
    public string DebFields { get; set; } = "tool\t1.2.3-1\tamd64";

    /// <summary>Gets the table that <c>flatpak remotes</c> prints.</summary>
    public List<string> Remotes { get; } = [];

    /// <summary>Gets or sets the row of a remote that <c>flatpak remote-add</c> adds; the declared address by default.</summary>
    public string? AddedRemote { get; set; }

    /// <summary>Gets or sets what another program of the account does with the staged files just before root copies them.</summary>
    public Action<IReadOnlyList<string>>? BeforeCopy { get; set; }

    /// <summary>Gets or sets what another account does when the first program starts.</summary>
    public Action? OnFirstCommand { get; set; }

    /// <summary>Gets the content of each file that <c>flatpak remote-add</c> read.</summary>
    public List<string> AddedFiles { get; } = [];

    /// <summary>Gets the path that <c>mise which</c> prints for a program; a selected one by default.</summary>
    public Dictionary<string, string> Which { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the rows that <c>snap connections</c> prints after its header.</summary>
    public List<string> Connections { get; } = [];

    /// <summary>Gets the native packages that a refresh makes available; every name is available when empty.</summary>
    public HashSet<string> Unavailable { get; } = new(StringComparer.Ordinal);

    /// <summary>Writes a file with the status <paramref name="status"/>.</summary>
    public void SetFile(string path, string content, string status = Declared) => _files[path] = (status, Encoding.UTF8.GetBytes(content));

    /// <summary>Replaces the owner and mode of an existing file.</summary>
    public void SetStatus(string path, string status) => _files[path] = (status, _files[path].Content);

    /// <summary>Returns the content of a file, or <see langword="null"/> when it does not exist.</summary>
    public string? ReadFile(string path) => _files.TryGetValue(path, out var file) ? Encoding.UTF8.GetString(file.Content) : null;

    /// <summary>Deletes a file.</summary>
    public void Remove(string path) => _files.Remove(path);

    /// <summary>Installs a system program at its fixed path.</summary>
    public void SetProgram(string name) => SetFile("/usr/bin/" + name, name, "0:0:81ed");

    /// <summary>Marks an apt package as installed.</summary>
    public void SetPackage(string name, string version = "1.0") => _apt[name] = version;

    /// <summary>Marks a mise tool as active in the global configuration.</summary>
    public void SetTool(string name, string version) => _mise[name] = version;

    /// <inheritdoc />
    public Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _runs.Add(startInfo);
        if (_runs.Count == 1)
        {
            OnFirstCommand?.Invoke();
        }

        var elevated = startInfo.FileName == "/usr/bin/sudo";
        string[] line = elevated ? ["sudo", .. Unwrapped(startInfo.ArgumentList)] : [startInfo.FileName, .. startInfo.ArgumentList];
        var command = string.Join(' ', line);
        _commands.Add(command);
        if (line is ["sudo", "-k"])
        {
            return Task.FromResult(Failing == command ? new ProcessOutput(1, string.Empty, "synthetic failure") : Ok());
        }

        var program = line[elevated ? 1 : 0];
        var arguments = line[(elevated ? 2 : 1)..];
        return Task.FromResult(Failing is not null && command.Contains(Failing, StringComparison.Ordinal)
            ? new ProcessOutput(1, string.Empty, "synthetic failure")
            : Answer(Path.GetFileName(program), arguments));
    }

    private static IEnumerable<string> Unwrapped(IEnumerable<string> arguments)
    {
        string[] line = [.. arguments.SkipWhile(static argument => argument == "--")];
        return line is ["/usr/bin/env", "-i", ..] ? line.Skip(2).SkipWhile(static argument => argument.Contains('=', StringComparison.Ordinal)) : line;
    }

    private static ProcessOutput Ok(string output = "") => new(0, output);

    private static ProcessOutput Missing(string path) => new(1, string.Empty, $"{path}: No such file or directory");

    private static bool IsDownload(string path) => path.StartsWith(Path.GetTempPath(), StringComparison.Ordinal) && File.Exists(path);

    private ProcessOutput Answer(string program, string[] arguments) => program switch
    {
        "id" => Ok(Account + "\n"),
        "stat" => arguments[0] == "-L" ? Stat(arguments[1], arguments[3..]) : Stat(arguments[0], arguments[2..]),
        "sha256sum" => Read(arguments[^1], content => $"{Convert.ToHexStringLower(SHA256.HashData(content))}  {arguments[^1]}\n"),
        "cat" => Read(arguments[^1], Encoding.UTF8.GetString),
        "cp" => Copy(arguments[1]["--target-directory=".Length..], arguments[3..]),
        "install" => Install(arguments[^2], arguments[^1]),
        "rm" => Delete(arguments),
        "mktemp" => Ok(PrivateDirectory + "\n"),
        "dpkg" => Ok("amd64\n"),
        "dpkg-query" => Ok(string.Concat(_apt.Select(static package => $"{package.Key}\t{package.Value}\tii \n"))),
        "dpkg-deb" => Ok(DebFields),
        "apt-cache" => Ok(Unavailable.Contains(arguments[^1]) ? string.Empty : $"Package: {arguments[^1]}\n"),
        "apt-get" => AptGet(arguments),
        "env" => AptGet(arguments[2..]),
        "flatpak" => Flatpak(arguments),
        "snap" => Snap(arguments),
        "mise" => Mise(arguments),
        "cargo" => Ok(),
        "cargo-binstall" => Ok(),
        "pwsh" => Ok(),
        "brew" => Ok(),
        _ => throw new InvalidOperationException($"The host has no program {program}."),
    };

    private ProcessOutput Stat(string format, string[] paths)
    {
        List<string> lines = [];
        foreach (var path in paths)
        {
            var status = _files.TryGetValue(path, out var file) ? file.Status : IsDownload(path) ? "1000:1000:81a4" : null;
            if (status is null)
            {
                return Missing(path);
            }

            lines.Add(format switch
            {
                "--format=%f" => status.Split(':')[2],
                "--format=%u" => status.Split(':')[0],
                _ => status,
            });
        }

        return Ok(string.Join('\n', lines) + "\n");
    }

    private ProcessOutput Read(string path, Func<byte[], string> format) =>
        _files.TryGetValue(path, out var file) ? Ok(format(file.Content)) : Missing(path);

    private ProcessOutput Copy(string directory, string[] sources)
    {
        BeforeCopy?.Invoke(sources);
        foreach (var source in sources)
        {
            var status = new FileInfo(source).LinkTarget is null ? Declared : "0:0:a1ff";
            _files[$"{directory}/{Path.GetFileName(source)}"] = (status, File.ReadAllBytes(source));
        }

        return Ok();
    }

    private ProcessOutput Install(string source, string target)
    {
        _files[target] = (Declared, _files[source].Content);
        return Ok();
    }

    private ProcessOutput Delete(string[] arguments)
    {
        foreach (var path in arguments.SkipWhile(static argument => argument != "--").Skip(1))
        {
            foreach (var file in _files.Keys.Where(key => key == path || key.StartsWith(path + "/", StringComparison.Ordinal)).ToArray())
            {
                _files.Remove(file);
            }
        }

        return Ok();
    }

    private ProcessOutput AptGet(string[] arguments)
    {
        if (arguments.Contains("update"))
        {
            SetFile(Index, "index");
            return Ok();
        }

        foreach (var selector in arguments.SkipWhile(static argument => argument != "install").Skip(1).Where(static argument => argument != "--"))
        {
            var fields = DebFields.Split('\t');
            var (name, version) = selector.EndsWith(".deb", StringComparison.Ordinal) ? (fields[0], fields[1]) : (selector, "1.0");
            _apt[name] = version;
            if (name is "flatpak")
            {
                SetProgram(name);
            }
            else if (name is "snapd")
            {
                SetProgram("snap");
            }
        }

        return Ok();
    }

    private ProcessOutput Flatpak(string[] arguments)
    {
        if (arguments[0] == "remote-add")
        {
            var location = arguments[^1];
            if (_files.TryGetValue(location, out var file))
            {
                AddedFiles.Add(Encoding.UTF8.GetString(file.Content));
                location = "https://apps.example.com/repo/file";
            }

            Remotes.Add(AddedRemote ?? $"{arguments[^2]}\t{location[..location.LastIndexOf('/', StringComparison.Ordinal)]}/\t");
        }

        return Ok(arguments[0] == "remotes" ? string.Concat(Remotes.Select(static remote => remote + "\n")) : string.Empty);
    }

    private ProcessOutput Snap(string[] arguments)
    {
        if (arguments[0] == "connect")
        {
            Connections.Add($"example {arguments[1]} {(arguments.Length > 2 ? arguments[2] : ":" + arguments[1].Split(':')[1])} manual");
        }

        return Ok(Connections.Count == 0 || arguments[0] != "connections"
            ? string.Empty
            : "Interface  Plug  Slot  Notes\n" + string.Concat(Connections.Select(static connection => connection + "\n")));
    }

    private ProcessOutput Mise(string[] arguments)
    {
        if (arguments[0] == "which")
        {
            return Ok(Which.GetValueOrDefault(arguments[1], "/selected/bin/" + arguments[1]) + "\n");
        }

        if (arguments[0] == "exec")
        {
            return Ok("{}");
        }

        if (arguments[0] == "use")
        {
            var tool = arguments[^1].Split('@');
            _mise[tool[0]] = tool[1] + ".0.0";
        }

        return Ok("{" + string.Join(',', _mise.Select(static tool =>
            $$"""{{'"'}}{{tool.Key}}":[{"version":"{{tool.Value}}","installed":true,"active":true}]""")) + "}");
    }
}
