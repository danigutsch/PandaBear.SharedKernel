using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>
/// An in-memory Linux host with systemd and the upstream Nix installer, behind a process runner. A program changes the host only as its
/// real counterpart would, and nothing on the test machine except the temporary directories of the setup.
/// </summary>
internal sealed class FakeNixHost : IProcessRunner
{
    /// <summary>The system configuration of Nix.</summary>
    public const string Configuration = "/etc/nix/nix.conf";

    /// <summary>The program of the default profile.</summary>
    public const string DefaultProgram = "/nix/var/nix/profiles/default/bin/nix";

    /// <summary>The content of the installer in the archive.</summary>
    public const string Installer = "synthetic installer";

    private const string PrivateDirectory = "/var/tmp/apt-bootstrap.0123456789";
    private const string GroupLine = "build-users-group = nixbld\n";

    private readonly Dictionary<string, HostFile> _files = new(StringComparer.Ordinal);
    private readonly List<string> _commands = [];
    private readonly List<string> _changes = [];
    private readonly HashSet<string> _apt = new(StringComparer.Ordinal);
    private bool _socket;

    /// <summary>Creates a host with systemd, an empty <c>/etc/nix</c>, and without Nix.</summary>
    public FakeNixHost()
    {
        foreach (var directory in new[] { "/etc", "/etc/nix", "/run/systemd/system" })
        {
            _files[directory] = HostFile.Directory();
        }

        _files["/usr/bin/sudo"] = new HostFile("0", "81ed", string.Empty);
    }

    /// <summary>Gets every command line in order, with <c>sudo</c> written first for an elevated one.</summary>
    public IReadOnlyList<string> Commands => _commands;

    /// <summary>Gets the unpacked archives, installer runs, enabled units, and appended texts, in order.</summary>
    public IReadOnlyList<string> Changes => _changes;

    /// <summary>Gets the start information of the last installer run.</summary>
    public ProcessStartInfo? InstallerRun { get; private set; }

    /// <summary>Gets the start information of the last run of <c>nix</c> on the system configuration.</summary>
    public ProcessStartInfo? NixRun { get; private set; }

    /// <summary>Gets the start information of the last run of <c>tar</c>.</summary>
    public ProcessStartInfo? TarRun { get; private set; }

    /// <summary>Gets the lock directory that existed while the installer ran.</summary>
    public string? LockDuringInstall { get; private set; }

    /// <summary>Gets the content that a moved configuration had while the installer ran.</summary>
    public string? SavedDuringInstall { get; private set; }

    /// <summary>Gets or sets the text that a failing command line contains.</summary>
    public string? Failing { get; set; }

    /// <summary>Gets or sets a path that this account cannot access.</summary>
    public string? Denied { get; set; }

    /// <summary>Gets or sets a path whose status cannot be read.</summary>
    public string? Unreadable { get; set; }

    /// <summary>Gets or sets the end of the message that <c>stat</c> prints for a missing path.</summary>
    public string MissingMessage { get; set; } = "No such file or directory";

    /// <summary>Gets or sets whether the installer fails after it wrote the configuration, without creating the store.</summary>
    public bool InstallerFails { get; set; }

    /// <summary>Gets or sets whether a failing installer already created the store.</summary>
    public bool StoreBeforeFailure { get; set; }

    /// <summary>Gets or sets whether systemd knows the socket.</summary>
    public string SocketState { get; set; } = "loaded";

    /// <summary>Gets or sets the group that the saved configuration sets, or <see langword="null"/> to read it from the file.</summary>
    public string? EffectiveGroup { get; set; }

    /// <summary>Gets or sets whether the <c>nix</c> command itself is refused until the configuration enables it.</summary>
    public bool CommandDisabled { get; set; }

    /// <summary>Gets or sets a feature that the installed <c>nix</c> does not know, and so never reports.</summary>
    public string? UnknownFeature { get; set; }

    /// <summary>Gets or sets what happens on the host after the archive was unpacked.</summary>
    public Action? AfterUnpack { get; set; }

    /// <summary>Gets or sets what happens while the installer runs.</summary>
    public Action? DuringInstall { get; set; }

    /// <summary>Gets or sets what happens on the host after the installer created the store.</summary>
    public Action? AfterInstall { get; set; }

    /// <summary>Creates a file or replaces it.</summary>
    public void SetFile(string path, string content, string mode = "81a4", string owner = "0") => _files[path] = new HostFile(owner, mode, content);

    /// <summary>Creates a directory that root owns.</summary>
    public void SetDirectory(string path, string mode = "41ed") => _files[path] = HostFile.Directory(mode);

    /// <summary>Deletes a file or directory.</summary>
    public void Remove(string path) => _files.Remove(path);

    /// <summary>Returns the file at a path, or <see langword="null"/>. A moved file is the same object.</summary>
    public HostFile? Find(string path) => _files.GetValueOrDefault(path);

    /// <summary>Makes the default profile hold a usable program.</summary>
    public void InstallNix()
    {
        foreach (var directory in new[] { "/nix", "/nix/var", "/nix/var/nix", "/nix/var/nix/profiles" })
        {
            _files[directory] = HostFile.Directory();
        }

        _files[DefaultProgram] = new HostFile("0", "81ed", string.Empty);
    }

    /// <summary>Makes the daemon socket enabled and active.</summary>
    public void StartDaemon() => _socket = true;

    /// <inheritdoc />
    public Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var elevated = startInfo.FileName == "/usr/bin/sudo";
        string[] line = elevated
            ? [.. startInfo.ArgumentList.SkipWhile(static argument => argument is "--" or "/usr/bin/env" or "-i" || argument.StartsWith("PATH=", StringComparison.Ordinal)
                || argument.StartsWith("LC_ALL=", StringComparison.Ordinal) || argument.StartsWith("DEBIAN_FRONTEND=", StringComparison.Ordinal))]
            : [startInfo.FileName, .. startInfo.ArgumentList];
        var command = (elevated ? "sudo " : string.Empty) + string.Join(' ', line);
        _commands.Add(command);
        if (Failing is not null && command.Contains(Failing, StringComparison.Ordinal))
        {
            return Task.FromResult(Refused("synthetic failure"));
        }

        var output = command == "sudo -k" ? Ok() : Answer(startInfo, Path.GetFileName(line[0]), line[1..], elevated);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(output);
    }

    private static ProcessOutput Ok(string output = "") => new(0, output);

    private static ProcessOutput Refused(string error = "", int exitCode = 1) => new(exitCode, string.Empty, error);

    private ProcessOutput Answer(ProcessStartInfo start, string program, string[] arguments, bool elevated) => (program, elevated) switch
    {
        ("stat", _) => Stat(arguments[0], arguments[2..]),
        ("test", false) => Test(arguments[0], arguments[1]),
        ("systemctl", false) => Systemctl(arguments),
        ("tail", false) => Ok(_files[arguments[^1]].Content[^Math.Min(_files[arguments[^1]].Content.Length, int.Parse(arguments[0]["--bytes=".Length..], CultureInfo.InvariantCulture))..]),
        ("sha256sum", _) => Ok($"{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(_files[arguments[^1]].Content)))}  {arguments[^1]}\n"),
        ("tar", false) => Unpack(start, arguments),
        ("sh", false) => Install(start, arguments),
        ("nix", false) => Nix(start, arguments),
        ("systemctl", true) => EnableSocket(arguments),
        ("mktemp", true) => Ok(PrivateDirectory + "\n"),
        ("cp", true) => Copy(arguments),
        ("rm", true) => Ok(),
        ("sync", true) => Ok(),
        ("mkdir", true) => MakeDirectory(arguments[^1]),
        ("rmdir", true) => _files.Remove(arguments[^1]) ? Ok() : Refused(),
        ("install", true) => MakeDirectory(arguments[^1]),
        ("mv", true) => Move(arguments[^2], arguments[^1], overwrite: arguments[0] == "-fT"),
        ("dd", true) => Append(arguments),
        ("dpkg", false) => Ok("amd64\n"),
        ("dpkg-query", false) => Ok(string.Concat(_apt.Select(static package => $"{package}\t1.0\tii \n"))),
        ("apt-cache", false) => Ok($"Package: {arguments[^1]}\n"),
        ("apt-get", true) => _apt.Add(arguments[^1]) ? Ok() : Refused(),
        ("cargo" or "cargo-binstall", false) => Ok(),
        _ => throw new InvalidOperationException($"The host has no program {program}, or not with this privilege."),
    };

    private ProcessOutput Stat(string format, string[] paths)
    {
        List<string> lines = [];
        foreach (var path in paths)
        {
            if (path == Unreadable)
            {
                return Refused($"stat: cannot statx '{path}': Permission denied");
            }

            if (!_files.TryGetValue(path, out var file))
            {
                return Refused($"stat: cannot statx '{path}': {MissingMessage}");
            }

            lines.Add(format == "--format=%f" ? file.Mode : $"{file.Owner}:{file.Mode}");
        }

        return Ok(string.Join('\n', lines) + "\n");
    }

    private ProcessOutput Test(string condition, string path) =>
        _files.TryGetValue(path, out var file) && path != Denied && condition == (file.IsDirectory || path == DefaultProgram ? "-x" : "-r") ? Ok() : Refused();

    private ProcessOutput Systemctl(string[] arguments) => arguments switch
    {
        ["show", "--property=LoadState", "--value", "nix-daemon.socket"] => Ok(SocketState + "\n"),
        ["is-enabled" or "is-active", "--quiet", "nix-daemon.socket"] => _socket ? Ok() : Refused(),
        _ => Refused(),
    };

    private ProcessOutput EnableSocket(string[] arguments)
    {
        _changes.Add(string.Join(' ', arguments));
        _socket = true;
        return Ok();
    }

    private ProcessOutput Unpack(ProcessStartInfo start, string[] arguments)
    {
        TarRun = start;
        _changes.Add("tar");
        var directory = arguments[^1]["--directory=".Length..];
        var distribution = Path.GetFileName(arguments[^2]["--file=".Length..]).Replace(".tar.xz", string.Empty, StringComparison.Ordinal);
        Directory.CreateDirectory(Path.Combine(directory, distribution));
        File.WriteAllText(Path.Combine(directory, distribution, "install"), Installer);
        AfterUnpack?.Invoke();
        return Ok();
    }

    private ProcessOutput Install(ProcessStartInfo start, string[] arguments)
    {
        InstallerRun = start;
        DuringInstall?.Invoke();
        LockDuringInstall = _files.Keys.FirstOrDefault(static path => path.StartsWith("/run/lock/", StringComparison.Ordinal));
        SavedDuringInstall = _files.FirstOrDefault(static file => file.Key.EndsWith("-before-install", StringComparison.Ordinal)).Value?.Content;
        _changes.Add("installer " + string.Join(' ', arguments.Skip(1).Where(static argument => !Path.IsPathRooted(argument))));
        var extra = arguments.Contains("--nix-extra-conf-file") ? File.ReadAllText(arguments[^1]) : string.Empty;
        SetFile(Configuration, extra + GroupLine);
        if (!InstallerFails || StoreBeforeFailure)
        {
            InstallNix();
            AfterInstall?.Invoke();
        }

        return InstallerFails ? Refused() : Ok();
    }

    private ProcessOutput Nix(ProcessStartInfo start, string[] arguments)
    {
        var directory = start.Environment["NIX_CONF_DIR"]!;
        if (arguments[^1] == "build-users-group")
        {
            var included = File.ReadAllText(Path.Combine(directory, "nix.conf"))["include ".Length..].TrimEnd('\n');
            return Ok((EffectiveGroup ?? Setting(included, "build-users-group")) + "\n");
        }

        NixRun = start;
        if (CommandDisabled && arguments[0] != "--extra-experimental-features" && !Features().Contains("nix-command", StringComparison.Ordinal))
        {
            return Refused("error: experimental Nix feature 'nix-command' is disabled; add '--extra-experimental-features nix-command' to enable it");
        }

        return arguments[^1] == "experimental-features" ? Ok(Features() + "\n") : Ok();
    }

    private string Features()
    {
        var features = _files.ContainsKey(Configuration)
            ? Setting(Configuration, "experimental-features") + " " + Setting(Configuration, "extra-experimental-features")
            : string.Empty;
        return string.Join(' ', features.Split(' ').Where(feature => feature != UnknownFeature));
    }

    private string Setting(string path, string name) => _files[path].Content.Split('\n')
        .LastOrDefault(line => line.StartsWith(name + " = ", StringComparison.Ordinal))?[(name.Length + 3)..] ?? string.Empty;

    private ProcessOutput Copy(string[] arguments)
    {
        foreach (var source in arguments.SkipWhile(static argument => argument != "--").Skip(1))
        {
            SetFile($"{PrivateDirectory}/{Path.GetFileName(source)}", File.ReadAllText(source));
        }

        return Ok();
    }

    private ProcessOutput MakeDirectory(string path)
    {
        if (_files.ContainsKey(path))
        {
            return Refused($"mkdir: cannot create directory '{path}': File exists");
        }

        SetDirectory(path);
        return Ok();
    }

    private ProcessOutput Move(string source, string target, bool overwrite)
    {
        if (_files.ContainsKey(target) && !overwrite)
        {
            return Refused();
        }

        _files.Remove(source, out var file);
        _files[target] = file!;
        return Ok();
    }

    private ProcessOutput Append(string[] arguments)
    {
        var text = _files[arguments[0]["if=".Length..]].Content;
        var target = arguments[1]["of=".Length..];
        _changes.Add($"append to {target}: {text.Trim()}");
        if (_files.TryGetValue(target, out var file))
        {
            file.Content += text;
        }
        else
        {
            SetFile(target, text);
        }

        return Ok();
    }

    /// <summary>A file or directory; moving it keeps the object, so an identical reference means a kept inode.</summary>
    internal sealed class HostFile(string owner, string mode, string content)
    {
        /// <summary>Gets the user ID of the owner.</summary>
        public string Owner { get; } = owner;

        /// <summary>Gets the raw mode in hexadecimal digits.</summary>
        public string Mode { get; } = mode;

        /// <summary>Gets or sets the content.</summary>
        public string Content { get; set; } = content;

        /// <summary>Gets whether the mode is that of a directory.</summary>
        public bool IsDirectory => Mode.StartsWith('4', StringComparison.Ordinal);

        /// <summary>Creates a directory that root owns.</summary>
        public static HostFile Directory(string mode = "41ed") => new("0", mode, string.Empty);
    }
}
