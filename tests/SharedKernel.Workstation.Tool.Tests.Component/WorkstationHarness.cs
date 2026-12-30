using System.CommandLine;
using System.Diagnostics;
using System.Net;
using System.Runtime.Versioning;
using SharedKernel.Backups.Restic.Tests.Unit;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Tests.Unit;
using SharedKernel.Workstation.Tests.Unit;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Runs the real command tree over a repository root and a host whose programs answer from a script.</summary>
internal sealed class WorkstationHarness : IDisposable
{
    /// <summary>The <c>gitHubCliBridge</c> section for two programs in the home directory.</summary>
    public const string GitHubSection = """ "gitHubCliBridge": { "host": "github.com", "credentialCli": "~/credential-gh", "cli": "~/gh" } """;

    private readonly TemporaryDirectory _root = new();

    /// <summary>Creates a host.</summary>
    /// <param name="sections">The sections of the configuration, as JSON properties.</param>
    /// <param name="answer">Answers the programs; without it a program that runs fails the test.</param>
    public WorkstationHarness(string sections, Func<RecordedProcessRun, ProcessOutput>? answer = null)
    {
        Runner = ScriptedProcessRunner.Answering(answer ?? (static run => throw new InvalidOperationException($"The host got {run.FileName}.")));
        Configure(sections);
    }

    /// <summary>Gets the runner of every program.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets or sets whether the host runs Windows; it runs Linux otherwise.</summary>
    public bool IsWindows { get; set; }

    /// <summary>Gets or sets whether the host runs macOS, which is neither Linux nor Windows.</summary>
    public bool IsMacOS { get; set; }

    /// <summary>Gets or sets whether the process has administrator rights.</summary>
    public bool IsElevated { get; set; }

    /// <summary>Gets or sets the home directory of the account, which is the root without a value.</summary>
    public string? Home { get; set; }

    /// <summary>Gets or sets the document on standard input, which is a terminal without one.</summary>
    public string? Input { get; set; }

    /// <summary>Gets or sets a standard input that takes the place of <see cref="Input"/>.</summary>
    public Stream? InputStream { get; set; }

    /// <summary>Gets or sets how long standard input may take. The default does not end a test early.</summary>
    public TimeSpan InputLimit { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Gets or sets the power schemes.</summary>
    public IAcPowerStore? PowerStore { get; set; }

    /// <summary>Gets the scheduled task.</summary>
    public FakeTaskStore ScheduledTask { get; } = new();

    /// <summary>Gets the addresses that a browser opened.</summary>
    public List<Uri> Opened { get; } = [];

    /// <summary>Gets the registered fonts.</summary>
    public FakeFontStore Fonts { get; } = new();

    /// <summary>Gets or sets what sends a notification.</summary>
    public HttpMessageHandler? NotificationHandler { get; set; }

    /// <summary>Gets or sets what answers the requests to GitHub. A run that sends one fails the test without a value.</summary>
    public HttpMessageHandler GitHubHandler { get; set; } = new RefusingHttpMessageHandler();

    /// <summary>Gets the standard output of a command that writes bytes.</summary>
    public MemoryStream OutputStream { get; } = new();

    /// <summary>Gets or sets the IPv4 addresses of each network interface, with their prefixes.</summary>
    public Func<string, IReadOnlyList<string>> InterfaceAddresses { get; set; } = static _ => [];

    /// <summary>Gets or sets what checks that a guest accepts a connection.</summary>
    public Func<Task> ProbeGuest { get; set; } = static () => Task.CompletedTask;

    /// <summary>Gets or sets what runs a program with content on its standard input. A run that starts one fails the test without a value.</summary>
    public Func<ProcessStartInfo, ReadOnlyMemory<byte>, CancellationToken, Task<ProcessOutput>> SendInput { get; set; } =
        static (_, _, _) => throw new InvalidOperationException("The host sends nothing.");

    /// <summary>Gets or sets what runs the programs that change the host without a limit, which is <see cref="Runner"/> without a value.</summary>
    public IProcessRunner? UnlimitedRunner { get; set; }

    /// <summary>Gets or sets the address of the session bus of the desktop session, which the host lacks without a value.</summary>
    public string? SessionBus { get; set; }

    /// <summary>Gets or sets what runs the program of the keyring. A run that starts it fails the test without a value.</summary>
    public Func<ProcessStartInfo, ReadOnlyMemory<byte>, CancellationToken, Task<CapturedProcessOutput>> RunKeyring { get; set; } =
        static (_, _, _) => throw new InvalidOperationException("The host has no keyring.");

    /// <summary>Gets or sets the vault, which has no item without a value.</summary>
    public IToolRunner Vault { get; set; } = new FakeVault();

    /// <summary>Gets the path of the program of the keyring, which is missing until a test writes it.</summary>
    public string SecretTool => Path.Join(_root.Path, "usr/bin/secret-tool");

    /// <summary>Gets or sets what finds the program that decrypts. A run that starts it fails the test without a value.</summary>
    public Func<ISopsTool> FindSops { get; set; } = static () => throw new InvalidOperationException("The host has no program that decrypts.");

    /// <summary>Gets or sets the command line that starts the tool again.</summary>
    public IReadOnlyList<string> Self { get; set; } = ["/example/workstation"];

    /// <summary>Gets the programs of the declared packages. None is installed without a value.</summary>
    public ExecutableMap Executables { get; } = new();

    /// <summary>Gets the programs that took the place of the process, with the count of their arguments.</summary>
    public List<(GitHubCliLaunch Launch, int ArgumentCount)> Replacements { get; } = [];

    /// <summary>Gets the root of the repository, which is the home directory and the root of the system too.</summary>
    public string Root => _root.Path;

    /// <summary>Gets the programs that ran, with their arguments.</summary>
    public string[] Commands => [.. Runner.Runs.Select(static run => $"{run.FileName} {string.Join(' ', run.Arguments)}")];

    /// <summary>Gets the programs that ran, with their arguments, without <c>sudo -k</c> and the look for <c>sudo</c> before it.</summary>
    public string[] Started => [.. Commands.Where(static command => command is not ("/usr/bin/sudo -k" or "/usr/bin/stat --format=%f -- /usr/bin/sudo"))];

    /// <summary>Creates a host with an enabled ufw and the <c>ufw</c> section.</summary>
    public static WorkstationHarness WithUfw(Func<RecordedProcessRun, ProcessOutput> answer)
    {
        WorkstationHarness harness = new(""" "ufw": { "rules": [{ "port": "8443/tcp", "action": "allow" }] } """, answer);
        harness.Write("usr/sbin/ufw", string.Empty);
        harness.Write("etc/default/ufw", "IPV6=no\n");
        harness.Write("etc/ufw/ufw.conf", "ENABLED=yes\n");
        return harness;
    }

    /// <summary>Creates a host with the <c>lanRoute</c> section, a delivered prefix, and the programs of <paramref name="host"/>.</summary>
    [UnsupportedOSPlatform("windows")]
    public static WorkstationHarness WithLanRoute(LanRouteHost host)
    {
        WorkstationHarness harness = new(LanRouteHost.Section, run => run switch
        {
            { FileName: "/usr/bin/stat" } or { FileName: "/usr/bin/sudo", Arguments: ["-k"] } => new ProcessOutput(0, "89ed\n"),
            { FileName: "/usr/bin/sudo" } => host.Answer(string.Join(' ', run.Arguments.SkipWhile(static argument => argument != "LC_ALL=C").Skip(1)), isElevated: true),
            _ => host.Answer($"{run.FileName} {string.Join(' ', run.Arguments)}", isElevated: false),
        });
        harness.Write("usr/sbin/ip", string.Empty);
        harness.Write("usr/bin/nmcli", string.Empty);
        harness.Write("lan/prefix", LanRouteHost.Prefix);
        File.SetUnixFileMode(Path.Join(harness.Root, "lan/prefix"), UnixFileMode.UserRead | UnixFileMode.UserWrite);
        return harness;
    }

    /// <summary>
    /// Creates a host whose account has one Git credential helper, which keeps credentials in a file below the root. The empty value
    /// before it drops the helpers of the machine that runs the test.
    /// </summary>
    public static WorkstationHarness WithCredentialStore(string sections, string file)
    {
        WorkstationHarness harness = new(sections);
        harness.Write(".gitconfig", $"[credential]\n\thelper =\n\thelper = store --file {Path.Join(harness.Root, file)}\n");
        return harness;
    }

    /// <summary>Creates a host with two installations of the GitHub CLI, whose keyring has <paramref name="token"/>.</summary>
    public static WorkstationHarness WithGitHubClis(string token)
    {
        WorkstationHarness harness = new(GitHubSection, run => run.FileName == "/usr/bin/test"
            ? new ProcessOutput(run.Arguments[0] is "-x" or "-O" ? 0 : 1, string.Empty)
            : new ProcessOutput(0, token + "\n"));
        harness.Write("credential-gh", string.Empty);
        harness.Write("gh", string.Empty);
        return harness;
    }

    /// <summary>Writes the configuration.</summary>
    /// <param name="sections">The sections, as JSON properties.</param>
    public void Configure(params string[] sections) =>
        Write(WorkstationConfiguration.RelativePath, $$"""{ {{string.Join(',', sections.Where(static section => section.Length > 0).Prepend("\"version\": 1"))}} }""");

    /// <summary>Writes a shell script below the root that its owner can run.</summary>
    public void WriteScript(string name, string body)
    {
        Write(name, $"#!/bin/sh\n{body}\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Path.Combine(Root, name), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>Runs the real tool as a process whose home and runtime directory is the root.</summary>
    public async Task<ProcessOutput> RunProcess(params string[] arguments)
    {
        ProcessStartInfo startInfo = new(
            PathExecutableResolver.Default.Resolve("dotnet"),
            [Path.Combine(AppContext.BaseDirectory, "SharedKernel.Workstation.Tool.dll"), .. arguments]);
        startInfo.Environment["HOME"] = Root;
        startInfo.Environment["XDG_RUNTIME_DIR"] = Root;
        startInfo.Environment["GH_REPO"] = "example/other";
        startInfo.Environment["GH_HOST"] = "other.example.invalid";
        return await new BoundedProcessRunner(TimeSpan.FromMinutes(1)).Run(startInfo, null, TestContext.Current.CancellationToken);
    }

    /// <summary>Writes a file below the root.</summary>
    public void Write(string path, string content)
    {
        var file = Path.Combine(_root.Path, path);
        var directory = Path.GetDirectoryName(file)!;
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(directory);
        }
        else
        {
            Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        File.WriteAllText(file, content);
        if (!OperatingSystem.IsWindows())
        {
            // WHY: The umask of a developer can let the group write, and files that root installs are refused then.
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }
    }

    /// <summary>Writes the files that a guest is made from, and the programs of its first steps.</summary>
    public void WriteGuestHost()
    {
        Write("files/policy.json", """{ "allowedDomains": [] }""");
        Write("files/cloud-init.yaml", GuestSettings.CloudInit);
        Write("files/vendor.asc", GuestSettings.Vendor);
        foreach (var program in new[] { "ip", "lvs", "lvcreate", "cryptsetup", "wipefs" })
        {
            Write("usr/sbin/" + program, string.Empty);
        }
    }

    /// <summary>Runs a command line.</summary>
    public async Task<CommandRun> Run(params string[] arguments) => await Run(TestContext.Current.CancellationToken, arguments);

    /// <summary>Runs a command line that can be canceled.</summary>
    public async Task<CommandRun> Run(CancellationToken cancellationToken, params string[] arguments)
    {
        using InvariantStringWriter output = new();
        using InvariantStringWriter error = new();
        InvocationConfiguration configuration = new() { Output = output, Error = error, EnableDefaultExceptionHandler = false };
        var exitCode = await CommandLine().Parse(arguments).InvokeAsync(configuration, cancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Creates the commands of the tool for this host.</summary>
    public Command CommandLine() => WorkstationCommandLine.Create(_root.Path, Host());

    /// <inheritdoc />
    public void Dispose() => _root.Dispose();

    private ToolHost Host() => new()
    {
        Workstation = new WorkstationHost
        {
            Observer = Runner,
            OpenFonts = () => Fonts,
            OpenTask = _ => new AccountTask("S-1-5-21-1", "Example\\user", ScheduledTask),
            OpenAddress = Opened.Add,
            FindTailscale = () => IsWindows ? "tailscale.exe" : "/usr/bin/tailscale",
            Changer = UnlimitedRunner ?? Runner,
            IsLinux = !IsWindows && !IsMacOS,
            IsWindows = IsWindows,
            IsElevated = IsElevated,
            Home = Home ?? _root.Path,
            Account = "example",
            RuntimeDirectory = _root.Path,
            OpenPowerStore = _ => PowerStore ?? throw new InvalidOperationException("The host has no power schemes."),
            FindPodman = static () => "/example/podman",
            OpenPipeHost = () => new FakeEnginePipeHost { StateDirectory = Path.Join(_root.Path, "state"), Profile = Home ?? _root.Path },
            AssignedAddresses = static () => [IPAddress.Parse("198.51.100.7")],
            SystemRoot = _root.Path,
            InterfaceAddresses = name => InterfaceAddresses(name),
            ProbeGuest = async (_, _, _, _) => await ProbeGuest(),
            SendInput = async (startInfo, input, cancellationToken) => await SendInput(startInfo, input, cancellationToken),
        },
        OpenInput = () => InputStream ?? (Input is null ? null : new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Input))),
        InputLimit = InputLimit,
        Replace = (launch, argumentCount) => Replacements.Add((launch, argumentCount)),
        NotificationHandler = NotificationHandler,
        FindSops = () => FindSops(),
        Executables = Executables,
        PackageObserver = Runner,
        GuestChanger = Runner,
        OpenOutput = () => OutputStream,
        Self = Self,
        GitHubHandler = GitHubHandler,
        SecretTool = SecretTool,
        SessionBus = SessionBus,
        VaultRunner = Vault,
        RunKeyring = async (startInfo, input, cancellationToken) => await RunKeyring(startInfo, input, cancellationToken),
    };
}
