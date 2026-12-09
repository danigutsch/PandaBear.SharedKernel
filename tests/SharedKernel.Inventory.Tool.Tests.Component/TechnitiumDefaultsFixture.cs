using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the commands with their production defaults: the process environment for credentials and the real transport, aimed at a closed loopback port.</summary>
internal sealed class TechnitiumDefaultsFixture : IDisposable
{
    private readonly TemporaryDirectory directory = new();
    private readonly string variable = "SHAREDKERNEL_TEST_TECHNITIUM_" + Guid.NewGuid().ToString("N");

    /// <summary>Sets the credential variable that the declarations reference, or leaves it unset.</summary>
    internal TechnitiumDefaultsFixture(bool present) => Environment.SetEnvironmentVariable(variable, present ? "fixture-default-secret" : null);

    /// <summary>Runs <c>technitium</c> with default operators and the given verb arguments, adding the declaration path.</summary>
    internal async Task<(int Exit, string Error)> Run(string group, string verb, params string[] more)
    {
        var path = Path.Join(directory.Path, "defaults.yml");
        var declaration = group == "adblock" ? AdblockFixture.Declaration : MetricsTokenFixture.Declaration;
        await File.WriteAllTextAsync(path, declaration.Replace("http://dns-admin.example.test:5380", "http://127.0.0.1:1", StringComparison.Ordinal)
            .Replace("TECHNITIUM_TEST_PASSWORD", variable, StringComparison.Ordinal), TestContext.Current.CancellationToken);
        var root = new RootCommand { TechnitiumCommandLine.Create() };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exit = await root.Parse(["technitium", group, verb, "--site", path, .. more]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        transcript.ShouldNotContain("fixture-default-secret", StringComparison.Ordinal);
        return (exit, error.ToString());
    }

    /// <summary>Gets a token output path under the fixture directory.</summary>
    internal string TokenFile => Path.Join(directory.Path, "default.token");

    /// <summary>Gets the name of the variable that holds the credential, so it can double as a token reference.</summary>
    internal string Variable => variable;

    /// <summary>Clears the variable and removes the declaration.</summary>
    public void Dispose()
    {
        Environment.SetEnvironmentVariable(variable, null);
        directory.Dispose();
    }
}
