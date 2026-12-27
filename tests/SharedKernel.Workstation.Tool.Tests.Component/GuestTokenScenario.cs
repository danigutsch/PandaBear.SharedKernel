using System.Net;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.Workstation.Tests.Unit;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>A host whose guest has a recorded host key, a GitHub that creates tokens, and an SSH client that copies them.</summary>
[SupportedOSPlatform("linux")]
internal sealed class GuestTokenScenario : IDisposable
{
    /// <summary>The token that GitHub returns.</summary>
    public const string Token = "ghs_synthetic";

    private const string Access = ".secrets/sandbox-vm/";

    /// <summary>Creates the host.</summary>
    public GuestTokenScenario()
    {
        Harness = new WorkstationHarness($"\"guestVm\": {GuestSettings.With(string.Empty, null)}", Answer)
        {
            InterfaceAddresses = name => name == "sandboxbr0" ? Addresses : [],
            GitHubHandler = new RecordingHandler(this),
        };
        using var key = RSA.Create(2048);
        Harness.Write("usr/bin/ssh", string.Empty);
        Harness.Write("usr/bin/scp", string.Empty);
        WritePrivate("github-app.pem", key.ExportPkcs8PrivateKeyPem());
        WritePrivate("github-app.json", """{ "appId": 1, "installationId": 2 }""");
        WritePrivate("ssh_ed25519", "a synthetic private key");
        WritePrivate("known_hosts", $"172.30.5.10 ssh-ed25519 {SshKeys.Ed25519(1)}\n");
    }

    /// <summary>Gets the host.</summary>
    public WorkstationHarness Harness { get; }

    /// <summary>Gets or sets the addresses of the bridge.</summary>
    public IReadOnlyList<string> Addresses { get; set; } = ["172.30.5.1/24"];

    /// <summary>Gets or sets what makes GitHub fail.</summary>
    public Exception? GitHubFailure { get; set; }

    /// <summary>Gets or sets a word of the commands in the guest that fail.</summary>
    public string? Failing { get; set; }

    /// <summary>Gets the bodies of the requests to GitHub.</summary>
    public List<string> Requests { get; } = [];

    /// <summary>Gets the copied content with the permissions of its file.</summary>
    public (string Content, UnixFileMode Mode)? Copied { get; private set; }

    /// <summary>Gets the names that the runtime directory has besides the files of the host.</summary>
    public string[] Leftovers => [.. Directory.GetFileSystemEntries(Harness.Root, "workstation-*")];

    /// <summary>Delivers a token.</summary>
    public async Task<CommandRun> Deliver() => await Harness.Run("guest-vm", "token");

    /// <summary>Removes the record of the host key.</summary>
    public void RemoveRecord() => File.Delete(Path.Join(Harness.Root, Access, "known_hosts"));

    /// <inheritdoc />
    public void Dispose() => Harness.Dispose();

    private void WritePrivate(string name, string content)
    {
        Harness.Write(Access + name, content);
        File.SetUnixFileMode(Path.Join(Harness.Root, Access, name), UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private ProcessOutput Answer(RecordedProcessRun run)
    {
        if (run.Arguments.FirstOrDefault(static argument => argument.EndsWith("/token", StringComparison.Ordinal) && File.Exists(argument)) is { } file && run.FileName.EndsWith("scp", StringComparison.Ordinal))
        {
            Copied = (File.ReadAllText(file), File.GetUnixFileMode(file));
        }

        return Failing is { } word && string.Join(' ', run.Arguments).Contains(word, StringComparison.Ordinal)
            ? new ProcessOutput(1, string.Empty, "refused\u001b[2J")
            : new ProcessOutput(0, string.Empty);
    }

    private sealed class RecordingHandler(GuestTokenScenario scenario) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            scenario.Requests.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return scenario.GitHubFailure is { } failure
                ? throw failure
                : new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent($$"""{ "token": "{{Token}}" }""", Encoding.UTF8, "application/json") };
        }
    }
}
