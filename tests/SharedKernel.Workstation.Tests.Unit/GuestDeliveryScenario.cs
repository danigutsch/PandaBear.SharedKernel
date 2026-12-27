using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A host that has everything for the delivery of a token to its guest, and an SSH client that takes what it gets.</summary>
[SupportedOSPlatform("linux")]
internal sealed class GuestDeliveryScenario : IDisposable
{
    /// <summary>The synthetic token.</summary>
    public const string Token = "ghs_synthetic";

    private readonly TemporaryDirectory _root;
    private readonly TemporaryDirectory _home = new();
    private readonly TemporaryDirectory _system = new();

    /// <summary>Creates the host.</summary>
    /// <param name="setting">The path of a setting of the guest that is replaced, or an empty text.</param>
    /// <param name="json">The setting as JSON, or <see langword="null"/> to remove it.</param>
    public GuestDeliveryScenario(string setting = "", string? json = null)
    {
        _root = ConfiguredRoot.Create(GuestSettings.Configuration(GuestSettings.With(setting, json)));
        Directory.CreateDirectory(Access, HomeFileModes.OwnerOnlyDirectory);
        Directory.CreateDirectory(Path.Join(_system.Path, "usr/bin"));
        File.WriteAllText(Client, string.Empty);
        Write("ssh_ed25519", "a synthetic private key");
        Record("172.30.5.10");
    }

    /// <summary>Gets the directory with the files for the login.</summary>
    public string Access => Path.Join(_home.Path, ".config/sandbox-vm");

    /// <summary>Gets or sets the addresses of the bridge.</summary>
    public IReadOnlyList<string> Addresses { get; set; } = ["172.30.5.1/24"];

    /// <summary>Gets or sets the command line that relays the connection.</summary>
    public IReadOnlyList<string> Connect { get; set; } = ["/example/workstation", "guest-vm", "connect"];

    /// <summary>Gets or sets what happens right before the address of the bridge is read.</summary>
    public Action BeforeAddress { get; set; } = static () => { };

    /// <summary>Gets or sets what the probe of the guest does.</summary>
    public Func<Task> Probe { get; set; } = static () => Task.CompletedTask;

    /// <summary>Gets or sets what the SSH client does.</summary>
    public Func<Task<ProcessOutput>> Answer { get; set; } = static () => Task.FromResult(new ProcessOutput(0, string.Empty));

    /// <summary>Gets the connections that were probed.</summary>
    public List<string> Probes { get; } = [];

    /// <summary>Gets the SSH clients that got content on standard input.</summary>
    public List<ProcessStartInfo> Clients { get; } = [];

    /// <summary>Gets a copy of what the SSH client got.</summary>
    public string? Sent { get; private set; }

    /// <summary>Gets the memory that the SSH client got.</summary>
    public ReadOnlyMemory<byte> SentMemory { get; private set; }

    private string Client => Path.Join(_system.Path, "usr/bin/ssh");

    /// <summary>Creates the delivery.</summary>
    public async Task<GuestTokenDelivery> Create() =>
        GuestTokenDelivery.Create(await WorkstationConfiguration.Read(_root.Path, TestContext.Current.CancellationToken), Host(), Connect);

    /// <summary>Checks the delivery.</summary>
    public async Task Check()
    {
        var delivery = await Create();
        await delivery.Check(TestContext.Current.CancellationToken);
    }

    /// <summary>Delivers the token.</summary>
    public async Task Deliver() => await Deliver(Token);

    /// <summary>Delivers another token.</summary>
    public async Task Deliver(string token)
    {
        var delivery = await Create();
        await delivery.Deliver(token, TestContext.Current.CancellationToken);
    }

    /// <summary>Records the host key of the guest under a name.</summary>
    public void Record(string name) => Write("known_hosts", $"{name} ssh-ed25519 {SshKeys.Ed25519(1)}\n");

    /// <summary>Writes a file for the login that only the account can read.</summary>
    public void Write(string name, string content)
    {
        var path = Path.Join(Access, name);
        File.WriteAllText(path, content);
        File.SetUnixFileMode(path, HomeFileModes.OwnerOnly);
    }

    /// <summary>Removes a file for the login.</summary>
    public void Remove(string name) => File.Delete(Path.Join(Access, name));

    /// <summary>Removes the SSH client.</summary>
    public void RemoveClient() => File.Delete(Client);

    /// <inheritdoc />
    public void Dispose()
    {
        _root.Dispose();
        _home.Dispose();
        _system.Dispose();
    }

    private WorkstationHost Host()
    {
        var runner = ScriptedProcessRunner.Answering(static run => throw new InvalidOperationException($"The host got {run.FileName}."));
        return new WorkstationHost
        {
            Observer = runner,
            Changer = runner,
            IsLinux = true,
            IsWindows = false,
            IsElevated = false,
            Home = _home.Path,
            Account = "example",
            RuntimeDirectory = null,
            OpenPowerStore = static _ => throw new InvalidOperationException("The host has no power schemes."),
            FindPodman = static () => null,
            SystemRoot = _system.Path,
            InterfaceAddresses = name =>
            {
                BeforeAddress();
                return name == "sandboxbr0" ? Addresses : [];
            },
            ProbeGuest = async (device, address, port, _) =>
            {
                Probes.Add($"{device} {address} {port}");
                await Probe();
            },
            SendInput = async (startInfo, input, _) =>
            {
                Clients.Add(startInfo);
                Sent = Encoding.UTF8.GetString(input.Span);
                SentMemory = input;
                return await Answer();
            },
        };
    }
}
