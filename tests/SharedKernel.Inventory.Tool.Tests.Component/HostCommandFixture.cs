using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs a host CLI command with an isolated trust directory and an observable SSH client.</summary>
internal sealed class HostCommandFixture : IDisposable
{
    private readonly TemporaryDirectory directory = new();
    private readonly EnvironmentVariableScope identity;
    private readonly string site;

    /// <summary>Stages public test data and a unique login identity reference for one invocation.</summary>
    internal HostCommandFixture()
    {
        var variable = "GUEST_" + Guid.NewGuid().ToString("N").ToUpperInvariant();
        var key = Path.Join(directory.Path, "test-identity");
        File.WriteAllText(key, "Synthetic identity path used by the recorded client.");
        File.WriteAllText(Path.Join(directory.Path, "guest.host"), "[192.0.2.18]:2922 ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8g\n");
        site = Path.Join(directory.Path, "site.yaml");
        File.WriteAllText(site, $$"""
            schemaVersion: 1
            networks: [{id: transport}]
            roles: []
            hosts:
              - id: guest
                roles: []
                addresses: [{network: transport, value: '192.0.2.18'}]
                hardwareFacts: {}
                management:
                  project: test-deployment
                  network: transport
                  port: 2922
                  user: owner
                  knownHostsFile: guest.host
                  identityEnvironment: {{variable}}
                  stagingRoot: /home/owner/staging
                  stateRoot: /var/lib/site-deployment
            """);
        identity = new EnvironmentVariableScope(variable, key);
    }

    /// <summary>Directory containing this isolated synthetic site.</summary>
    internal string Root => directory.Path;

    /// <summary>Invokes the operator command and captures its diagnostics.</summary>
    internal async Task<(int ExitCode, string Output, string Error)> Invoke(IProcessRunner controller, string verb, params string[] options) =>
        await InvokeGroup(controller, "host", verb, options);

    /// <summary>Invokes a service CLI operation against the synthetic managed host.</summary>
    internal async Task<(int ExitCode, string Output, string Error)> InvokeServices(IProcessRunner controller, string verb, params string[] options) =>
        await InvokeGroup(controller, "services", verb, options);

    private async Task<(int ExitCode, string Output, string Error)> InvokeGroup(IProcessRunner controller, string group, string verb, string[] options)
    {
        var executables = new ExecutableMap(name => Path.Combine(directory.Path, name));
        var root = new RootCommand { HostCommandLine.Create(executables, controller), ServiceCommandLine.Create(executables, controller) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse([group, verb, "--site", site, "--host", "guest", .. options]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        return (result, output.ToString(), error.ToString());
    }

    /// <inheritdoc />
    public void Dispose()
    {
        identity.Dispose();
        directory.Dispose();
    }
}
