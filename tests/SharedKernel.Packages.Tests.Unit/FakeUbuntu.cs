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

    private readonly Dictionary<string, (string Status, byte[] Content)> _files = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _apt = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _mise = new(StringComparer.Ordinal);
    private readonly List<string> _commands = [];
    private readonly List<ProcessStartInfo> _runs = [];

    /// <summary>Creates a host with a release codename and without any package manager besides apt.</summary>
    public FakeUbuntu() => SetFile("/etc/os-release", "ID=ubuntu\nVERSION_CODENAME=\"example\"\n");

    /// <summary>Gets every command line in order, with <c>sudo</c> written first for an elevated one.</summary>
    public IReadOnlyList<string> Commands => _commands;

    /// <summary>Gets the start information of every run.</summary>
    public IReadOnlyList<ProcessStartInfo> Runs => _runs;

    /// <summary>Gets the elevated command lines.</summary>
    public IReadOnlyList<string> Elevated => [.. _commands.Where(static command => command.StartsWith("sudo ", StringComparison.Ordinal))];

    /// <summary>Gets or sets the text that a failing command line contains.</summary>
    public string? Failing { get; set; }

    /// <summary>Gets or sets the path of the index that a refresh creates.</summary>
    public string Index { get; set; } = "/var/lib/apt/lists/packages.example.com_apt_dists_example_InRelease";

    /// <summary>Gets or sets the package fields that <c>dpkg-deb</c> prints.</summary>
    public string DebFields { get; set; } = "tool\t1.2.3-1\tamd64";

    /// <summary>Gets the table that <c>flatpak remotes</c> prints.</summary>
    public List<string> Remotes { get; } = [];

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
        var elevated = startInfo.FileName == "/usr/bin/sudo";
        string[] arguments = elevated ? [.. startInfo.ArgumentList.Skip(2)] : [.. startInfo.ArgumentList];
        var program = elevated ? startInfo.ArgumentList[1] : startInfo.FileName;
        var command = string.Join(' ', [.. elevated ? ["sudo"] : Array.Empty<string>(), program, .. arguments]);
        _commands.Add(command);
        return Task.FromResult(Failing is not null && command.Contains(Failing, StringComparison.Ordinal)
            ? new ProcessOutput(1, string.Empty, "synthetic failure")
            : Answer(Path.GetFileName(program), arguments));
    }

    private static ProcessOutput Ok(string output = "") => new(0, output);

    private static ProcessOutput Missing(string path) => new(1, string.Empty, $"{path}: No such file");

    private static bool IsDownload(string path) => path.StartsWith(Path.GetTempPath(), StringComparison.Ordinal) && File.Exists(path);

    private ProcessOutput Answer(string program, string[] arguments) => program switch
    {
        "stat" => Stat(arguments[0], arguments[2..]),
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

            lines.Add(format == "--format=%f" ? status.Split(':')[2] : status);
        }

        return Ok(string.Join('\n', lines) + "\n");
    }

    private ProcessOutput Read(string path, Func<byte[], string> format) =>
        _files.TryGetValue(path, out var file) ? Ok(format(file.Content)) : Missing(path);

    private ProcessOutput Copy(string directory, string[] sources)
    {
        foreach (var source in sources)
        {
            _files[$"{directory}/{Path.GetFileName(source)}"] = (Declared, File.ReadAllBytes(source));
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
            Remotes.Add($"{arguments[^2]}\t{arguments[^1][..arguments[^1].LastIndexOf('/', StringComparison.Ordinal)]}/\t");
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
        if (arguments[0] == "use")
        {
            var tool = arguments[^1].Split('@');
            _mise[tool[0]] = tool[1] + ".0.0";
        }

        return Ok("{" + string.Join(',', _mise.Select(static tool =>
            $$"""{{'"'}}{{tool.Key}}":[{"version":"{{tool.Value}}","installed":true,"active":true}]""")) + "}");
    }
}
