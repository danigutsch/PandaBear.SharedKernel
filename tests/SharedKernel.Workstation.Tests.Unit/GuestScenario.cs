using System.Net;
using System.Runtime.Versioning;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>
/// A host that starts with the programs of the guest and nothing else, and that remembers what its programs changed. So a second run sees the result
/// of the first.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class GuestScenario : IDisposable
{
    private const string Lists = "/1.0/";
    private const UnixFileMode Directories = HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    private static readonly string[] Programs =
        ["usr/sbin/ip", "usr/sbin/lvs", "usr/sbin/lvcreate", "usr/sbin/cryptsetup", "usr/sbin/wipefs", "usr/sbin/zpool", "usr/sbin/ufw", "usr/sbin/squid", "usr/bin/incus", "usr/bin/ssh-keygen", "usr/bin/timeout"];

    private const string MappedDevice = "/dev/mapper/sandbox-vm";

    private readonly TemporaryDirectory _root;
    private readonly TemporaryDirectory _system = new();
    private readonly TemporaryDirectory _home = new();
    private readonly string _runtime;

    /// <summary>Creates a host for the synthetic section, or for another one.</summary>
    /// <param name="section">The section, from <see cref="GuestSettings.With"/>.</param>
    public GuestScenario(string? section = null)
    {
        _root = ConfiguredRoot.Create(GuestSettings.Configuration(section ?? GuestSettings.With(string.Empty, null)));
        WriteSource("files/policy.json", """{ "allowedDomains": ["*.cdn.example.org", "registry.example.org"] }""");
        WriteSource("files/cloud-init.yaml", GuestSettings.CloudInit);
        WriteSource("files/vendor.asc", GuestSettings.Vendor);
        File.SetUnixFileMode(_system.Path, Directories);
        _runtime = Directory.CreateDirectory(Path.Join(_system.Path, "run/user"), HomeFileModes.OwnerOnlyDirectory).FullName;
        foreach (var program in Programs)
        {
            Write(program, string.Empty);
        }

        Write("proc/self/mountinfo", "22 1 8:1 / / rw - ext4 /dev/sda1 rw\n");
        Directory.CreateDirectory(Path.Join(_system.Path, "sys/dev/block/252:0/holders"), Directories);
        Directory.CreateDirectory(Path.Join(_system.Path, "sys/dev/block/252:1/holders"), Directories);
        Write("sys/dev/block/252:1/slaves/dm-0/dev", "252:0\n");

        Observer = ScriptedProcessRunner.Answering(Observe);
        Privileged = new ScriptedProcessRunner(async (startInfo, _, cancellationToken) =>
            await Change(startInfo.FileName, [.. startInfo.ArgumentList], cancellationToken));
    }

    /// <summary>Gets what runs the programs of the account.</summary>
    public ScriptedProcessRunner Observer { get; }

    /// <summary>Gets what runs the programs of root.</summary>
    public ScriptedProcessRunner Privileged { get; }

    /// <summary>Gets the commands of root, with their program names only.</summary>
    public string[] Commands => [.. Privileged.Runs.Select(Line)];

    /// <summary>Gets the commands of root that change the host.</summary>
    public string[] Changes => [.. Commands.Where(static line => !IsRead(line))];

    /// <summary>Gets or sets the routes that <c>ip</c> prints, or <see langword="null"/> when it fails.</summary>
    public string? Routes { get; set; } = """[{ "dst": "default", "dev": "eth0" }]""";

    /// <summary>Gets or sets the logical volumes.</summary>
    public string Volumes { get; set; } = "  other\n";

    /// <summary>Gets or sets the identity of the logical volume.</summary>
    public string VolumeId { get; set; } = "volume-1";

    /// <summary>Gets or sets the signature on each block device.</summary>
    public string Signature { get; set; } = string.Empty;

    /// <summary>Gets or sets what <c>stat</c> prints for the key of the volume.</summary>
    public string KeyStatus { get; set; } = "regular file:0:400:64\n";

    /// <summary>Gets or sets what <c>stat</c> prints for the type of every device.</summary>
    public string DeviceType { get; set; } = "block special file";

    /// <summary>Gets or sets the UUID in the header of the encrypted volume.</summary>
    public string EncryptionId { get; set; } = "11111111-2222-3333-4444-555555555555";

    /// <summary>Gets or sets the first line of <c>ufw status</c>.</summary>
    public string FirewallStatus { get; set; } = "Status: active";

    /// <summary>Gets or sets what ufw does with incoming traffic that no rule names.</summary>
    public string FirewallPolicy { get; set; } = "deny";

    /// <summary>Gets the addresses and ports on which other programs of the host listen.</summary>
    public List<IPEndPoint> Listeners { get; } = [];

    /// <summary>Gets or sets what cancels a run, instead of the end of the test.</summary>
    public CancellationToken? Cancellation { get; set; }

    /// <summary>Gets the cloud-init data that reached the provider.</summary>
    public string? CloudInit { get; private set; }

    /// <summary>Gets the permissions of the file that held the cloud-init data.</summary>
    public UnixFileMode? CloudInitMode { get; private set; }

    /// <summary>Gets the objects of Incus, by their paths.</summary>
    public Dictionary<string, JsonObject> Objects { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the rows of <c>ufw status</c>, first those of IPv4 and then those of IPv6.</summary>
    public List<string> Firewall { get; } = [];

    /// <summary>Gets the units that run and start with the system.</summary>
    public HashSet<string> Units { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the state that systemd reports for a unit that is on.</summary>
    public string ActiveState { get; set; } = "active";

    /// <summary>Gets or sets what happens after a unit is disabled.</summary>
    public Action<string> Disabled { get; set; } = static _ => { };

    /// <summary>Gets or sets the public host key of the guest.</summary>
    public string HostKey { get; set; } = $"ssh-ed25519 {SshKeys.Ed25519(1)} root@sandbox\n";

    /// <summary>Gets or sets the answers of <c>cloud-init status</c>, the last of which repeats.</summary>
    public Queue<ProcessOutput> FirstBoot { get; } = new([Status("done")]);

    /// <summary>Gets or sets what answers a command of root before the host does.</summary>
    public Func<string, ProcessOutput?> Answers { get; set; } = static _ => null;

    /// <summary>Gets or sets whether a command in the guest never ends by itself.</summary>
    public bool Hangs { get; set; }

    /// <summary>Gets or sets how long the run waits for the guest.</summary>
    public GuestPatience Patience { get; set; } = new(TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(1));

    /// <summary>Gets the notes of the last run.</summary>
    public IReadOnlyList<string> Notes { get; private set; } = [];

    /// <summary>Gets the path of the directory for the login.</summary>
    public string Access => Path.Join(_home.Path, ".config/sandbox-vm");

    /// <summary>Returns an answer of <c>cloud-init status</c>.</summary>
    public static ProcessOutput Status(string status, string? extended = null) =>
        new(status == "error" ? 1 : 0, $"status: {status}\n{(extended is null ? string.Empty : $"extended_status: {extended}\n")}");

    /// <summary>Creates a host on which an apply ended well.</summary>
    public static async Task<GuestScenario> Converged()
    {
        GuestScenario host = new();
        var report = await host.Apply();
        return report.IsComplete ? host : throw new InvalidOperationException(report.Problems());
    }

    /// <summary>Plans without changing anything.</summary>
    public async Task<ConvergenceReport> Plan() => await Run(apply: false);

    /// <summary>Applies with elevation allowed.</summary>
    public async Task<ConvergenceReport> Apply() => await Run(apply: true);

    /// <summary>Writes a file of the system.</summary>
    public void Write(string path, string content)
    {
        var file = Path.Join(_system.Path, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!, Directories);
        File.WriteAllText(file, content);
        File.SetUnixFileMode(file, SystemFile.Mode);
    }

    /// <summary>Writes bytes that are no text to a file of the system.</summary>
    public void Write(string path, byte[] content)
    {
        Write(path, string.Empty);
        File.WriteAllBytes(Path.Join(_system.Path, path), content);
    }

    /// <summary>Changes the permissions of a file of the system.</summary>
    public void SetMode(string path, UnixFileMode mode) => File.SetUnixFileMode(Path.Join(_system.Path, path), mode);

    /// <summary>Returns the permissions of a file of the system.</summary>
    public UnixFileMode Mode(string path) => File.GetUnixFileMode(Path.Join(_system.Path, path));

    /// <summary>Gets the directories of files that wait for root.</summary>
    public string[] Leftovers => Directory.GetFileSystemEntries(_runtime);

    /// <summary>Returns the content of a file of the system, or <see langword="null"/>.</summary>
    public string? Read(string path) => Path.Join(_system.Path, path) is var file && File.Exists(file) ? File.ReadAllText(file) : null;

    /// <summary>Removes a file of the system.</summary>
    public void Remove(string path) => File.Delete(Path.Join(_system.Path, path));

    /// <summary>Writes a file of the repository that only the account can change.</summary>
    public void WriteSource(string name, string content)
    {
        var file = Path.Join(_root.Path, name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!, HomeFileModes.OwnerOnlyDirectory);
        File.WriteAllText(file, content);
        File.SetUnixFileMode(file, HomeFileModes.OwnerOnly);
    }

    /// <summary>Lets every account change a file of the repository.</summary>
    public void OpenSource(string name) => File.SetUnixFileMode(Path.Join(_root.Path, name), HomeFileModes.OwnerOnly | UnixFileMode.OtherWrite);

    /// <summary>Returns the first run of root whose line starts with a text.</summary>
    public RecordedProcessRun Command(string start) => Privileged.Runs.First(run => Line(run).StartsWith(start, StringComparison.Ordinal));

    /// <inheritdoc />
    public void Dispose()
    {
        _root.Dispose();
        _system.Dispose();
        _home.Dispose();
    }

    private static string Line(RecordedProcessRun run) => Line(run.FileName, run.Arguments);

    private static string Line(string program, IEnumerable<string> arguments) => $"{Path.GetFileName(program)} {string.Join(' ', arguments)}";

    private static bool IsRead(string line) => line.StartsWith("lvs ", StringComparison.Ordinal)
        || line.StartsWith("wipefs --no-act ", StringComparison.Ordinal)
        || line.StartsWith("test ", StringComparison.Ordinal)
        || line.StartsWith("stat ", StringComparison.Ordinal)
        || line.StartsWith("cryptsetup luksUUID ", StringComparison.Ordinal)
        || line.StartsWith("incus query /", StringComparison.Ordinal)
        || line.StartsWith("cat ", StringComparison.Ordinal)
        || line is "ufw status" or "ufw status verbose"
        || line.StartsWith("timeout ", StringComparison.Ordinal);

    private async Task<ConvergenceReport> Run(bool apply)
    {
        var token = Cancellation ?? TestContext.Current.CancellationToken;
        var configuration = await WorkstationConfiguration.ReadTrusted(_root.Path, token);
        GuestRun run = new(configuration.GuestVm!, _root.Path, Host(), Privileged) { Patience = Patience };
        var steps = new GuestVmSteps(run);
        var report = await new ConvergenceRun(steps.Steps).Run(apply, static (_, _) => true, token);
        Notes = steps.Notes;
        return report;
    }

    private WorkstationHost Host() => new()
    {
        Observer = Observer,
        Changer = Observer,
        IsLinux = true,
        IsWindows = false,
        IsElevated = false,
        Home = _home.Path,
        Account = "example",
        RuntimeDirectory = _runtime,
        OpenPowerStore = static _ => throw new InvalidOperationException("The host has no power schemes."),
        FindPodman = static () => throw new InvalidOperationException("The host has no podman."),
        AssignedAddresses = static () => [],
        SystemRoot = _system.Path,
        TcpListeners = () => Listeners,
    };

    private ProcessOutput Observe(RecordedProcessRun run)
    {
        switch (run.FileName)
        {
            case "/usr/sbin/ip":
                return Routes is null ? new ProcessOutput(2, string.Empty, "Cannot open netlink socket") : new ProcessOutput(0, Routes);
            case "/usr/bin/stat":
                return new ProcessOutput(0, "0:0\n");
            case "/usr/bin/systemctl":
                return Unit(run.Arguments[^1]);
            case "/usr/bin/ssh-keygen":
                CreateKey(run.Arguments[^1]);
                return new ProcessOutput(0, string.Empty);
            default:
                throw new InvalidOperationException($"The account ran {Line(run)}.");
        }
    }

    private ProcessOutput Unit(string unit)
    {
        var isOn = Units.Contains(unit);
        var isLoaded = isOn || Read("etc/systemd/system/" + unit) is not null;
        return new ProcessOutput(
            0, $"LoadState={(isLoaded ? "loaded" : "not-found")}\nActiveState={(isOn ? ActiveState : "inactive")}\nUnitFileState={(isOn ? "enabled" : "disabled")}\nNeedDaemonReload=no\n");
    }

    private static void CreateKey(string path)
    {
        foreach (var (file, content) in new[] { (path, "a synthetic private key"), (path + ".pub", $"ssh-ed25519 {SshKeys.Ed25519(9)} guest-sandbox-host\n") })
        {
            File.WriteAllText(file, content);
            File.SetUnixFileMode(file, HomeFileModes.OwnerOnly);
        }
    }

    private async Task<ProcessOutput> Change(string program, string[] arguments, CancellationToken cancellationToken)
    {
        var line = Line(program, arguments);
        if (Answers(line) is { } answer)
        {
            return answer;
        }

        switch (program)
        {
            case "/usr/bin/timeout":
                if (Hangs)
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }

                return InGuest(string.Join(' ', arguments[4..]));
            case "/usr/bin/incus":
                return Incus(arguments);
            case "/usr/bin/sh":
                CloudInit = await File.ReadAllTextAsync(arguments[^1], cancellationToken);
                CloudInitMode = File.GetUnixFileMode(arguments[^1]);
                break;
            case "/usr/sbin/ufw" when arguments is ["status", "verbose"]:
                return new ProcessOutput(0, $"{FirewallStatus}\nLogging: on (low)\nDefault: {FirewallPolicy} (incoming), allow (outgoing), disabled (routed)\nNew profiles: skip\n");
            case "/usr/sbin/ufw" when arguments[0] == "status":
                return new ProcessOutput(0, FirewallStatus + "\n\nTo                         Action      From\n--                         ------      ----\n" + string.Join('\n', Firewall) + "\n");
            case "/usr/sbin/ufw":
                ChangeFirewall(arguments[0], arguments[0] is "delete" or "prepend" ? arguments[1..] : arguments);
                break;
            case "/usr/bin/cat" when arguments is ["--", var source]:
                return new ProcessOutput(0, AsRoot(source, File.ReadAllText));
            case "/usr/bin/systemctl":
                Switch(arguments);
                break;
            case "/usr/bin/install" when arguments is ["-D", "-m", var mode, "--", var source, var target]:
                Write(target, await File.ReadAllTextAsync(source, cancellationToken));
                SetMode(target, (UnixFileMode)Convert.ToInt32(mode, 8));
                break;
            case "/usr/bin/cp" when arguments is [.., var source, var target]:
                Write(target, AsRoot(source, File.ReadAllText));
                SetMode(target, Mode(source));
                break;
            case "/usr/bin/mv" when arguments is ["--force", .., var source, var target]:
                File.Move(Path.Join(_system.Path, source), Path.Join(_system.Path, target), overwrite: true);
                break;
            case "/usr/bin/rm" when arguments is [.., var target]:
                Remove(target);
                break;
            default:
                return Volume(line);
        }

        return new ProcessOutput(0, string.Empty);
    }

    /// <summary>Changes the rows as ufw does: it adds no second rule for the same traffic, and succeeds without a change then.</summary>
    private void ChangeFirewall(string change, string[] rule)
    {
        var (action, bridge) = (rule[0].ToUpperInvariant(), rule[3]);
        var target = rule is [_, _, _, _, "to", "any", "port", var port, "proto", var protocol] ? $"{port}/{protocol}" : "Anywhere";
        foreach (var family in new[] { string.Empty, " (v6)" })
        {
            var (start, end) = ($"{target}{family} on {bridge} ", $" Anywhere{family}");
            if (change == "delete")
            {
                Firewall.Remove(start + action + end);
            }
            else if (!Firewall.Any(row => row.StartsWith(start, StringComparison.Ordinal) && row.EndsWith(end, StringComparison.Ordinal)))
            {
                var ipv6 = Firewall.FindIndex(static row => row.Contains("(v6)", StringComparison.Ordinal));
                var (first, last) = family.Length > 0 ? (ipv6, Firewall.Count) : (0, ipv6);
                var index = change == "prepend" ? first : last;
                Firewall.Insert(index < 0 ? Firewall.Count : index, start + action + end);
            }
        }
    }

    /// <summary>Uses a file of the system that the account may not read.</summary>
    private string AsRoot(string path, Func<string, string> read)
    {
        var mode = Mode(path);
        SetMode(path, mode | UnixFileMode.UserRead);
        var content = read(Path.Join(_system.Path, path));
        SetMode(path, mode);
        return content;
    }

    private void Switch(string[] arguments)
    {
        if (arguments[0] == "disable")
        {
            Units.Remove(arguments[^1]);
            Disabled(arguments[^1]);
        }
        else if (arguments[0] == "enable")
        {
            Units.Add(arguments[^1]);
        }
    }

    private ProcessOutput Volume(string line)
    {
        switch (line)
        {
            case "lvs --noheadings -o lv_name vg0":
                return new ProcessOutput(0, Volumes);
            case "lvs --noheadings -o lv_uuid vg0/sandbox":
                return new ProcessOutput(0, $"  {VolumeId}\n");
            case "cryptsetup luksUUID /dev/vg0/sandbox":
                return new ProcessOutput(0, EncryptionId + "\n");
            case "test -e /etc/sandbox-vm/luks.key":
                return new ProcessOutput(Read("etc/sandbox-vm/luks.key") is null ? 1 : 0, string.Empty);
            case "stat --format=%F:%u:%a:%s -- /etc/sandbox-vm/luks.key":
                return new ProcessOutput(0, KeyStatus);
            case var _ when line.StartsWith("stat --dereference --format=%F:%t:%T -- ", StringComparison.Ordinal):
                return new ProcessOutput(0, $"{DeviceType}:fc:{(line.EndsWith(MappedDevice, StringComparison.Ordinal) ? 1 : 0)}\n");
            case "stat --format=%u:%a:%s -- /etc/sandbox-vm/luks.key":
                return new ProcessOutput(0, KeyStatus.Split(':', 2)[1]);
            case "mv --no-clobber --no-target-directory -- /etc/sandbox-vm/luks.key.new /etc/sandbox-vm/luks.key":
                Write("etc/sandbox-vm/luks.key", "a synthetic key");
                break;
            case var _ when line.StartsWith("wipefs ", StringComparison.Ordinal):
                return new ProcessOutput(0, Signature);
            case var _ when line.StartsWith("lvcreate ", StringComparison.Ordinal):
                Volumes += "  sandbox\n";
                break;
            case var _ when line.StartsWith("cryptsetup open ", StringComparison.Ordinal):
                Write("dev/mapper/sandbox-vm", string.Empty);
                break;
        }

        return new ProcessOutput(0, string.Empty);
    }

    private ProcessOutput Incus(string[] arguments)
    {
        switch (arguments)
        {
            case ["query", "--request", "PUT", "--data", var body, var path]:
                Objects[path] = JsonNode.Parse(body)!.AsObject();
                break;
            case ["query", var path]:
                return Query(path);
            case ["storage", "create", var pool, ..]:
                Add("storage-pools/" + pool);
                break;
            case ["storage", "volume", "create", var pool, var volume]:
                Add($"storage-pools/{pool}/volumes/custom/{volume}");
                break;
            case ["network", "create", var bridge, .. var settings]:
                var network = Settings(settings);
                if (network["ipv4.address"]!.GetValue<string>() == "auto")
                {
                    network["ipv4.address"] = "10.20.30.1/24";
                }

                Add("networks/" + bridge)["config"] = network;
                break;
            case ["network", "acl", "create", var list]:
                var created = Add("network-acls/" + list);
                (created["description"], created["egress"], created["ingress"], created["config"]) = (string.Empty, new JsonArray(), new JsonArray(), new JsonObject());
                break;
            case ["init", _, var name, ..]:
                var guest = Add("instances/" + name);
                (guest["status"], guest["config"], guest["devices"]) = (
                    "Stopped",
                    new JsonObject { ["volatile.base_image"] = new string('a', 64) },
                    new JsonObject { ["root"] = new JsonObject { ["type"] = "disk", ["path"] = "/", ["pool"] = arguments[^1] } });
                guest["profiles"] = new JsonArray();
                break;
            case ["start", var name]:
                Objects[$"{Lists}instances/{name}"]["status"] = "Running";
                break;
            case ["config", "device", "set", var name, var device, var setting]:
                Objects[$"{Lists}instances/{name}"]["devices"]![device]![setting.Split('=')[0]] = Value(setting);
                break;
            case ["config", "device", "add", var name, var device, var type, .. var settings]:
                var added = Settings(settings);
                added["type"] = type;
                Objects[$"{Lists}instances/{name}"]["devices"]![device] = added;
                break;
            case ["config", "set", var name, var setting]:
                Objects[$"{Lists}instances/{name}"]["config"]![setting.Split('=')[0]] = Value(setting);
                break;
        }

        return new ProcessOutput(0, string.Empty);
    }

    private static string Value(string setting) => setting.Split('=', 2)[1];

    private static JsonObject Settings(IEnumerable<string> settings) =>
        [.. settings.Select(static setting => KeyValuePair.Create(setting.Split('=', 2)[0], (JsonNode?)Value(setting)))];

    private JsonObject Add(string path) => Objects[Lists + path] = [];

    private ProcessOutput Query(string path)
    {
        if (Objects.TryGetValue(path, out var found))
        {
            return new ProcessOutput(0, found.ToJsonString());
        }

        // WHY: Incus lists an object of another project with a query after its path.
        string[] listed = [.. Objects.Keys.Where(key => Path.GetDirectoryName(key) == path).Select(static key => key + "?project=default")];
        return new ProcessOutput(0, new JsonArray([.. listed.Select(static key => (JsonNode)key)]).ToJsonString());
    }

    private ProcessOutput InGuest(string command) => command switch
    {
        "exec sandbox -- /usr/bin/cloud-init status" => FirstBoot.Count > 1 ? FirstBoot.Dequeue() : new ProcessOutput(FirstBoot.Peek().ExitCode, FirstBoot.Peek().StandardOutput.Split("extended_")[0], FirstBoot.Peek().StandardError),
        "exec sandbox -- /usr/bin/cloud-init status --long" => FirstBoot.Peek(),
        "exec sandbox -- /usr/bin/cat /etc/ssh/ssh_host_ed25519_key.pub" => new ProcessOutput(0, HostKey),
        _ => throw new InvalidOperationException($"The guest got {command}."),
    };
}
