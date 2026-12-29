using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>
/// A Windows account in memory with a home directory, and a WSL distribution with another one. The script for the distribution runs for real in
/// the shell of this host. <c>ssh-keygen.exe</c> is a fake whose private key file holds the text of the public key.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class EnginePipeScenario : IDisposable
{
    /// <summary>The file with the known servers below the home directory of the Windows account.</summary>
    public const string KnownHosts = ".ssh/known_hosts";

    /// <summary>The file with the keys below the home directory of the distribution.</summary>
    public const string AuthorizedKeys = ".ssh/authorized_keys";

    /// <summary>The SSH server as the file with the known servers names it.</summary>
    public const string Server = "[127.0.0.1]:2222";

    /// <summary>The program that serves the pipe, below the home directory of the Windows account.</summary>
    public const string Program = "podman/win-sshproxy.exe";

    /// <summary>The identity file below the home directory of the Windows account.</summary>
    public const string Identity = ".ssh/id_example";

    /// <summary>Creates an account that has Podman and nothing else.</summary>
    /// <param name="linux">The home directory of the distribution, which this scenario then disposes, or <see langword="null"/> for a new one.</param>
    public EnginePipeScenario(HomeScenario? linux = null)
    {
        Linux = linux ?? new HomeScenario();
        Host = new FakeEnginePipeHost { StateDirectory = Windows.PathOf("state"), Profile = Windows.Home };
        Runner = ScriptedProcessRunner.Answering(Answer);
        _ = Windows.WithInstalled(Program, string.Empty);
        Podman = Windows.PathOf("podman/podman.exe");
    }

    /// <summary>Gets the home directory of the Windows account.</summary>
    public HomeScenario Windows { get; } = new();

    /// <summary>Gets the home directory of the account in the distribution.</summary>
    public HomeScenario Linux { get; }

    /// <summary>Gets the Windows account.</summary>
    public FakeEnginePipeHost Host { get; }

    /// <summary>Gets what runs the Windows programs.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets the programs that ran in the distribution with content on their standard input.</summary>
    public List<ProcessStartInfo> Scripts { get; } = [];

    /// <summary>Gets or sets the path of Podman.</summary>
    public string? Podman { get; set; }

    /// <summary>Gets or sets the public key that the SSH server has.</summary>
    public string ServerKey { get; set; } = Ecdsa(1);

    /// <summary>Gets or sets the number of the account in the distribution.</summary>
    public string UserId { get; set; } = "1000\n";

    /// <summary>Gets or sets the registered distributions.</summary>
    public string Distributions { get; set; } = "Other\nExample\n";

    /// <summary>Gets or sets whether <c>ssh-keygen</c> cannot open the private key without a passphrase.</summary>
    public bool HasPassphrase { get; set; }

    /// <summary>Gets or sets whether <c>wsl.exe</c> succeeds without running the script.</summary>
    public bool DropsScript { get; set; }

    /// <summary>Gets or sets the signal that ends the script right before the new file takes its place, or <see langword="null"/>.</summary>
    public string? EndingSignal { get; set; }

    /// <summary>Gets or sets how long a new helper may take. Only a test in which no engine answers waits that long.</summary>
    public TimeSpan Deadline { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>Gets or sets whether the process has administrator rights.</summary>
    public bool IsElevated { get; set; }

    /// <summary>Gets the line that the key of the pipe has in the distribution.</summary>
    public static string Line { get; } = LineOf(1);

    /// <summary>Returns the line of a key.</summary>
    public static string LineOf(byte key) => $"{EnginePipeDistribution.Options} ssh-ed25519 {SshKeys.Ed25519(key)} {EnginePipeDistribution.Comment}\n";

    /// <summary>Returns a synthetic public key of a server.</summary>
    public static string Ecdsa(int variant) => $"ecdsa-sha2-nistp256 {SshKeys.OfFields("ecdsa-sha2-nistp256", [8, 64 + variant])}";

    /// <summary>Returns a declaration.</summary>
    public static EnginePipeDeclaration Declaration(params string[] retired) => new("Example", retiredDockerHosts: retired);

    /// <summary>Returns a declaration with another name of the pipe.</summary>
    public static EnginePipeDeclaration Named(string name, params string[] retired) => new("Example", name, retired);

    /// <summary>Returns a client that belongs to the pipe.</summary>
    public static EngineClientDeclaration Client(string host = "127.0.0.1", string user = "example") =>
        new("example", user, host, "/run/user/1234/podman/podman.sock", "~/" + Identity, 2222);

    /// <summary>Writes the known servers of the Windows account.</summary>
    public EnginePipeScenario Knows(string text)
    {
        Host.EnsureDirectory(Windows.PathOf(".ssh"));
        _ = Windows.WithInstalled(KnownHosts, text, HomeFileModes.OwnerOnly);
        return this;
    }

    /// <summary>Writes the authorized keys of the distribution.</summary>
    public EnginePipeScenario Authorizes(string text, UnixFileMode mode = HomeFileModes.OwnerOnly)
    {
        Host.EnsureDirectory(Linux.PathOf(".ssh"));
        _ = Linux.WithInstalled(AuthorizedKeys, text, mode);
        return this;
    }

    /// <summary>Writes the private key of the Windows account.</summary>
    public EnginePipeScenario HasKey(byte key = 1)
    {
        Host.EnsureDirectory(Windows.PathOf(".ssh"));
        _ = Windows.WithInstalled(Identity, SshKeys.Ed25519(key), HomeFileModes.OwnerOnly);
        return this;
    }

    /// <summary>Lets other accounts change the helper.</summary>
    public void ExposeProgram() => Host.Exposed = Windows.PathOf(Program);

    /// <summary>Brings the account to the state after one apply, and forgets what happened.</summary>
    public async Task<EnginePipeScenario> Converged()
    {
        var report = await StepRun.Apply(Step());
        report.IsComplete.ShouldBeTrue(report.Failure());
        Host.Events.Clear();
        return this;
    }

    /// <summary>Creates the step.</summary>
    public EnginePipeStep Step(EnginePipeDeclaration? declaration = null) =>
        new(declaration ?? Declaration(), Client(), Windows.Home, Podman, Host, Runner, SendInput)
        {
            IsElevated = IsElevated,
            Deadline = Deadline,
            Interval = TimeSpan.FromMilliseconds(1),
        };

    /// <summary>Creates the pin of the server.</summary>
    public EnginePipePin Pin() => new(Windows.Home, Server, Host);

    /// <summary>Runs the script for the authorized keys.</summary>
    /// <param name="mode"><c>plan</c> or <c>apply</c>.</param>
    /// <param name="key">The Base64 text of the key.</param>
    public async Task RunScript(string mode, string key)
    {
        if (mode == "plan")
        {
            _ = await Distribution().IsAuthorized(key, TestContext.Current.CancellationToken);
        }
        else
        {
            await Distribution().Authorize(key, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Creates the distribution.</summary>
    public EnginePipeDistribution Distribution() => new("Example", "example", Runner, SendInput);

    /// <inheritdoc />
    public void Dispose()
    {
        Windows.Dispose();
        Linux.Dispose();
    }

    private async Task<ProcessOutput> SendInput(ProcessStartInfo startInfo, ReadOnlyMemory<byte> input, CancellationToken cancellationToken)
    {
        Scripts.Add(startInfo);
        if (DropsScript)
        {
            return new ProcessOutput(0, string.Empty);
        }

        if (EndingSignal is not null)
        {
            const string LastStep = "sync -- \"$new\"";
            var script = Encoding.ASCII.GetString(input.Span);
            script.ShouldContain(LastStep, StringComparison.Ordinal);
            input = Encoding.ASCII.GetBytes(script.Replace(LastStep, $"kill -{EndingSignal} $$", StringComparison.Ordinal));
        }

        // WHY: A shell cannot trap a signal that its parent ignores, and a test run in the background ignores INT.
        ProcessStartInfo local = EndingSignal is null
            ? new(startInfo.ArgumentList[5], startInfo.ArgumentList.Skip(6))
            : new("/usr/bin/env", [$"--default-signal={EndingSignal}", .. startInfo.ArgumentList.Skip(5)]);
        local.Environment["HOME"] = Linux.Home;
        var output = await new BoundedProcessRunner(TimeSpan.FromMinutes(1)).Capture(local, input, 4096, 4096, cancellationToken);
        return new ProcessOutput(output.ExitCode, string.Empty, output.StandardError);
    }

    private ProcessOutput Answer(RecordedProcessRun run) => (Path.GetFileName(run.FileName), run.Arguments.ToArray()) switch
    {
        ("wsl.exe", ["--list", "--quiet"]) => new ProcessOutput(0, Distributions),
        ("wsl.exe", ["--distribution", "Example", "--user", "example", "--exec", "/usr/bin/id", "-u"]) => new ProcessOutput(0, UserId),
        ("wsl.exe", ["--distribution", "Example", "--user", "example", "--exec", "/bin/cat", "/etc/ssh/ssh_host_ecdsa_key.pub"]) => new ProcessOutput(0, ServerKey + " root@example\n"),
        ("ssh-keygen.exe", ["-y", "-P", "", "-f", var path]) => HasPassphrase
            ? new ProcessOutput(255, string.Empty, "incorrect passphrase supplied to decrypt private key")
            : new ProcessOutput(0, $"ssh-ed25519 {File.ReadAllText(path)} {EnginePipeDistribution.Comment}\n"),
        ("ssh-keygen.exe", ["-q", "-t", "ed25519", "-N", "", "-C", EnginePipeDistribution.Comment, "-f", _]) => CreateKey(),
        _ => throw new InvalidOperationException($"The host got {run.FileName} {string.Join(' ', run.Arguments)}."),
    };

    private ProcessOutput CreateKey()
    {
        _ = HasKey();
        return new ProcessOutput(0, string.Empty);
    }
}
