using System.Text;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>A host of a desktop session, whose keyring is in memory, and Git that asks the helper about one address.</summary>
internal sealed class GitKeyringScenario : IDisposable
{
    /// <summary>The lines with which Git names the address.</summary>
    public const string Address = "protocol=https\nhost=forge.example.invalid\n";

    /// <summary>The password that no argument, variable, or message may have.</summary>
    public const string Password = "synthetic-secret";

    private GitKeyringScenario()
    {
    }

    /// <summary>Gets the host.</summary>
    public WorkstationHarness Harness { get; } = new(string.Empty);

    /// <summary>Gets the keyring.</summary>
    public FakeSecretTool Keyring { get; } = new();

    /// <summary>Creates a host with a session bus, the program of the keyring, and an empty keyring.</summary>
    public static GitKeyringScenario OnDesktop()
    {
        GitKeyringScenario scenario = new();
        scenario.Harness.SessionBus = "unix:path=/run/user/1234/bus";
        scenario.Harness.Write("usr/bin/secret-tool", string.Empty);
        scenario.Harness.RunKeyring = scenario.Keyring.Run;
        return scenario;
    }

    /// <summary>Makes the keyring keep a password of a user for the address, through the helper.</summary>
    public async Task Keep(string userName, string password = Password) =>
        await Ask("store", $"{Address}username={userName}\npassword={password}\n");

    /// <summary>Runs the helper as Git does, with the description of a credential on standard input.</summary>
    /// <param name="operation">The operation that Git names.</param>
    /// <param name="description">The lines of Git, or <see langword="null"/> for a terminal.</param>
    /// <returns>The run, whose output is what the helper answered to Git.</returns>
    public async Task<CommandRun> Ask(string operation, string? description)
    {
        Harness.Input = description;
        Harness.OutputStream.SetLength(0);
        var run = await Harness.Run("git-keyring", operation);
        return new CommandRun(run.ExitCode, run.Output + Encoding.UTF8.GetString(Harness.OutputStream.ToArray()), run.Error);
    }

    /// <inheritdoc />
    public void Dispose() => Harness.Dispose();
}
