using System.CommandLine;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>ntfy devices verify</c> against two in-memory servers and rejects any transcript that discloses a credential or any request that is not a read.</summary>
internal sealed class NtfyFixture : IDisposable
{
    /// <summary>The topic every device reads.</summary>
    internal const string Topic = "alerts";
    /// <summary>The password of the first device.</summary>
    internal const string PhonePassword = "phone-secret-value";
    /// <summary>The password of the second device.</summary>
    internal const string TabletPassword = "tablet-secret-value";
    /// <summary>The password of the drill reader.</summary>
    internal const string DrillPassword = "drill-secret-value";

    /// <summary>Synthetic declaration with two devices on both servers and a drill reader on the standby.</summary>
    internal const string Declaration = """
        version: 1
        servers:
          primary: https://ntfy.test
          standby: https://ntfy2.test
        devices:
          - name: phone-one
            passwordRef: PHONE_ONE_REF
            reads:
              - server: primary
                topic: alerts
              - server: standby
                topic: alerts
          - name: tablet-two
            passwordRef: TABLET_TWO_REF
            reads:
              - server: primary
                topic: alerts
        drill:
          server: standby
          user: drill-reader
          passwordRef: DRILL_REF
          topic: alerts
        """;
    private readonly TemporaryDirectory directory = new();

    /// <summary>Initializes servers whose users, grants and deny-all access match <see cref="Declaration"/>.</summary>
    internal NtfyFixture()
    {
        Primary.AddUser("phone-one", PhonePassword);
        Primary.AddUser("tablet-two", TabletPassword);
        Standby.AddUser("phone-one", PhonePassword);
        Standby.AddUser("drill-reader", DrillPassword);
        foreach (var (server, user) in new[] { (Primary, "phone-one"), (Primary, "tablet-two"), (Standby, "phone-one"), (Standby, "drill-reader") })
        {
            server.Grant(user, Topic);
        }

        Secrets["PHONE_ONE_REF"] = PhonePassword;
        Secrets["TABLET_TWO_REF"] = TabletPassword;
        Secrets["DRILL_REF"] = DrillPassword;
    }

    /// <summary>Gets the primary server.</summary>
    internal FakeNtfy Primary { get; } = new();

    /// <summary>Gets the standby server.</summary>
    internal FakeNtfy Standby { get; } = new();

    /// <summary>Gets the environment that supplies the passwords.</summary>
    internal Dictionary<string, string> Secrets { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets how many times the tool asked for a credential.</summary>
    internal int SecretReads { get; private set; }

    /// <summary>Gets how many times the tool opened a transport.</summary>
    internal int Transports { get; private set; }

    /// <summary>Gets the requests that were not reads, which must stay empty.</summary>
    internal IEnumerable<(string Method, string Path, bool Credentialed)> Writes => Primary.Requests.Concat(Standby.Requests).Where(static request => request.Method != "GET");

    /// <summary>Runs the command and returns its exit code and complete transcript.</summary>
    internal async Task<(int ExitCode, string Output)> Run(string declaration = Declaration, string timeout = "5")
    {
        var path = Path.Join(directory.Path, "private-ntfy.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var root = new RootCommand { NtfyCommandLine.Create(new NtfyDeviceOperator(Open, Secret)) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse(["ntfy", "devices", "verify", "--site", path, "--timeout", timeout]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        foreach (var secret in new[] { PhonePassword, TabletPassword, DrillPassword, "wrong-secret", "Basic " })
        {
            transcript.ShouldNotContain(secret, StringComparison.Ordinal);
        }

        transcript.ShouldNotContain("private-ntfy", StringComparison.Ordinal);
        Writes.ShouldBeEmpty();
        return (result, transcript);

        string? Secret(string reference)
        {
            SecretReads++;
            return Secrets.GetValueOrDefault(reference);
        }

        HttpMessageHandler Open()
        {
            Transports++;
            return new DelegateHttpMessageHandler((request, ct) => (request.RequestUri!.Host == "ntfy2.test" ? Standby : Primary).Handle(request, ct));
        }
    }

    /// <summary>Removes the temporary declaration.</summary>
    public void Dispose() => directory.Dispose();
}
