using System.Diagnostics;
using System.Net;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.Workstation.Tests.Unit;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>A host whose guest has a recorded host key, a GitHub that creates tokens, and an SSH client that sends them.</summary>
[SupportedOSPlatform("linux")]
internal sealed class GuestTokenScenario : IDisposable
{
    /// <summary>The token that GitHub returns.</summary>
    public const string Token = "ghs_synthetic";

    private const string Access = ".config/sandbox-vm/";

    /// <summary>Creates the host.</summary>
    /// <param name="setting">The path of a setting of the guest that is replaced, or an empty text.</param>
    /// <param name="json">The setting as JSON.</param>
    public GuestTokenScenario(string setting = "", string? json = null)
    {
        Harness = new WorkstationHarness($"\"guestVm\": {GuestSettings.With(setting, json)}")
        {
            SendInput = Send,
            InterfaceAddresses = name => name == "sandboxbr0" ? Addresses : [],
            GitHubHandler = new RecordingHandler(this),
        };
        using var key = RSA.Create(2048);
        Harness.Write("usr/bin/ssh", string.Empty);
        WritePrivate("github-app.pem", key.ExportPkcs8PrivateKeyPem());
        WritePrivate("github-app.json", """{ "appId": 1, "installationId": 2 }""");
        WritePrivate("ssh_ed25519", "a synthetic private key");
        WritePrivate("known_hosts", $"172.30.5.10 ssh-ed25519 {SshKeys.Ed25519(1)}\n");
        File.SetUnixFileMode(Path.GetDirectoryName(PathOf("github-app.pem"))!, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>Gets the host.</summary>
    public WorkstationHarness Harness { get; }

    /// <summary>Gets or sets the addresses of the bridge.</summary>
    public IReadOnlyList<string> Addresses { get; set; } = ["172.30.5.1/24"];

    /// <summary>Gets or sets what makes GitHub fail.</summary>
    public Exception? GitHubFailure { get; set; }

    /// <summary>Gets or sets what GitHub answers.</summary>
    public string GitHubAnswer { get; set; } =
        $$"""{ "token": "{{Token}}", "permissions": { "contents": "write", "metadata": "read" }, "repository_selection": "selected", "repositories": [{ "name": "example-repo" }] }""";

    /// <summary>Gets or sets what the SSH client does with what it gets.</summary>
    public Func<ProcessStartInfo, ReadOnlyMemory<byte>, CancellationToken, Task<ProcessOutput>> Client { get; set; } = static (_, _, _) => Task.FromResult(new ProcessOutput(0, string.Empty));

    /// <summary>Gets the bodies of the requests to GitHub.</summary>
    public List<string> Requests { get; } = [];

    /// <summary>Gets the programs that got content on standard input.</summary>
    public List<ProcessStartInfo> Clients { get; } = [];

    /// <summary>Gets a copy of what the SSH client got.</summary>
    public string? Sent { get; private set; }

    /// <summary>Gets the memory that the SSH client got.</summary>
    public ReadOnlyMemory<byte> SentMemory { get; private set; }

    /// <summary>Gets the names that the runtime directory has besides the files of the host.</summary>
    public string[] Leftovers => [.. Directory.GetFileSystemEntries(Harness.Root, "workstation-*")];

    /// <summary>Runs the command for the guest on this host, with what the SSH client got.</summary>
    /// <param name="startInfo">The SSH client.</param>
    /// <param name="input">What it got.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    public static async Task<ProcessOutput> RunHere(ProcessStartInfo startInfo, ReadOnlyMemory<byte> input, CancellationToken cancellationToken)
    {
        var output = await new BoundedProcessRunner().Capture(new ProcessStartInfo("/bin/sh", ["-c", startInfo.ArgumentList[^1]]), input, 1024, 1024, cancellationToken);
        return new ProcessOutput(output.ExitCode, string.Empty, output.StandardError);
    }

    /// <summary>Delivers a token.</summary>
    public async Task<CommandRun> Deliver() => await Deliver(TestContext.Current.CancellationToken);

    /// <summary>Delivers a token until the delivery is canceled.</summary>
    public async Task<CommandRun> Deliver(CancellationToken cancellationToken) => await Harness.Run(cancellationToken, "guest-vm", "token");

    /// <summary>Removes a file from the directory of the access.</summary>
    public void Remove(string name) => File.Delete(PathOf(name));

    /// <summary>Returns the path of a file in the directory of the access.</summary>
    public string PathOf(string name) => Path.Join(Harness.Root, Access, name);

    /// <summary>Writes a file that only the account can read to the directory of the access.</summary>
    public void WritePrivate(string name, string content)
    {
        Harness.Write(Access + name, content);
        File.SetUnixFileMode(PathOf(name), UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    /// <inheritdoc />
    public void Dispose() => Harness.Dispose();

    private async Task<ProcessOutput> Send(ProcessStartInfo startInfo, ReadOnlyMemory<byte> input, CancellationToken cancellationToken)
    {
        Clients.Add(startInfo);
        Sent = Encoding.UTF8.GetString(input.Span);
        SentMemory = input;
        return await Client(startInfo, input, cancellationToken);
    }

    private sealed class RecordingHandler(GuestTokenScenario scenario) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            scenario.Requests.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return scenario.GitHubFailure is { } failure
                ? throw failure
                : new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent(scenario.GitHubAnswer, Encoding.UTF8, "application/json") };
        }
    }
}
