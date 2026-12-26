using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A home directory whose <c>authorized_keys</c> the step publishes for the device <c>desk</c>.</summary>
[SupportedOSPlatform("linux")]
internal sealed class AuthorizedKeysScenario : IDisposable
{
    /// <summary>The published file below the home directory.</summary>
    public const string Active = ".ssh/authorized_keys";

    /// <summary>The recovery directory below the home directory.</summary>
    public const string Recovery = ".ssh/.example-recovery";

    private const string Device = "desk";

    private static readonly AuthorizedKeysDeclaration Declaration = new("# Example authorized_keys v1", ".example-recovery");

    /// <summary>Gets the home directory.</summary>
    public HomeScenario Home { get; } = new();

    /// <summary>Gets the published text.</summary>
    public string Published => Home.Installed(Active);

    /// <summary>Returns an entry for a synthetic key.</summary>
    public static string Entry(byte key) => $"ssh-ed25519 {SshKeys.Ed25519(key)} example";

    /// <summary>Returns the managed entries with their marker line.</summary>
    public static string Managed(params byte[] keys)
    {
        var body = string.Concat(keys.Select(static key => Entry(key) + "\n"));
        return $"# Example authorized_keys v1 desk {AuthorizedKeysText.Digest(System.Text.Encoding.UTF8.GetBytes(body))}\n{body}";
    }

    /// <summary>Creates the step.</summary>
    /// <param name="key">The only declared key.</param>
    /// <param name="exchange">Takes the place of the atomic exchange.</param>
    public AuthorizedKeysStep Step(byte key, Func<string, string, bool>? exchange = null) =>
        new(Declaration, new InboundKeys { Device = Device, AuthorizedKeys = [Entry(key)] }, Device, Home.Home)
        {
            Exchange = exchange ?? AtomicExchange.TryExchange,
        };

    /// <summary>Installs a file with the permissions that SSH expects.</summary>
    public AuthorizedKeysScenario WithInstalled(string content)
    {
        Home.WithInstalled(Active, content, HomeFileModes.OwnerOnly);
        File.SetUnixFileMode(Home.PathOf(".ssh"), HomeFileModes.OwnerOnlyDirectory);
        return this;
    }

    /// <summary>Starts an exchange that a failure interrupts.</summary>
    /// <param name="key">The declared key of the interrupted run.</param>
    /// <param name="isExchanged">Whether the names were already exchanged.</param>
    public async Task Interrupt(byte key, bool isExchanged) => await StepRun.Apply(Step(key, (staged, active) =>
    {
        if (isExchanged)
        {
            AtomicExchange.TryExchange(staged, active).ShouldBeTrue();
        }

        throw new IOException("Simulated interruption.");
    }));

    /// <summary>Returns the entries of the recovery directory whose names start with a kind.</summary>
    public string[] Retained(string kind) =>
        Directory.Exists(Home.PathOf(Recovery)) ? Directory.GetFiles(Home.PathOf(Recovery), kind + ".*") : [];

    /// <inheritdoc />
    public void Dispose() => Home.Dispose();
}
