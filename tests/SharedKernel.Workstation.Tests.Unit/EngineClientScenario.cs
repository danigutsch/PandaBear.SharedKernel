using System.Runtime.Versioning;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A Windows account with WSL, Podman, and environment variables. The files have Unix permissions, so the tests run on Linux.</summary>
[SupportedOSPlatform("linux")]
internal sealed class EngineClientScenario : IEngineClientEnvironment, IDisposable
{
    private const string Podman = "/example/podman.exe";

    /// <summary>Creates an account without a connection.</summary>
    /// <param name="hasIdentity">Whether a client identity is installed.</param>
    public EngineClientScenario(bool hasIdentity = true)
    {
        Runner = ScriptedProcessRunner.Answering(Answer);
        if (hasIdentity)
        {
            Home.Install(EngineCertificates.Identity(EngineRole.Client));
        }
    }

    /// <summary>Gets the directory of the local application data.</summary>
    public HomeScenario Home { get; } = new();

    /// <summary>Gets the runner of the account.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets the connections of Podman.</summary>
    public JsonArray Connections { get; } = [];

    /// <summary>Gets the variables of the account.</summary>
    public Dictionary<string, string> Values { get; } = [];

    /// <summary>Gets the variables that only the terminal has.</summary>
    public Dictionary<string, string> Terminal { get; } = [];

    /// <summary>Gets the variables in the order in which they were set.</summary>
    public List<string> Writes { get; } = [];

    /// <summary>Gets or sets a variable that Windows refuses.</summary>
    public string? Refused { get; set; }

    /// <summary>Gets or sets a variable that Windows does not keep.</summary>
    public string? Dropped { get; set; }

    /// <summary>Gets or sets whether the process has administrator rights.</summary>
    public bool IsElevated { get; set; }

    /// <summary>Gets or sets whether Podman loses the private key of a new connection.</summary>
    public bool LosesKey { get; set; }

    /// <summary>Gets or sets the registered distributions.</summary>
    public string Distributions { get; set; } = "Other\r\nExample\r\n";

    /// <summary>Gets or sets what Podman prints instead of its connections.</summary>
    public string? Printed { get; set; }

    /// <summary>Gets the directory of the installed identity.</summary>
    public string Identity => Home.PathOf("SharedKernel.Workstation/engine");

    /// <summary>Gets the arguments of every new connection.</summary>
    public string[] Added => [.. Runner.Runs.Where(static run => run.Arguments.Contains("add")).Select(static run => string.Join(' ', run.Arguments))];

    /// <summary>Returns a connection as Podman prints it.</summary>
    public static JsonObject Connection(string name, string uri, bool isDefault) => new()
    {
        ["Name"] = name,
        ["URI"] = uri,
        ["ReadWrite"] = true,
        ["Default"] = isDefault,
        ["Other"] = 1,
    };

    /// <summary>Creates the step.</summary>
    public EngineClientStep Step(EngineDeclaration? declaration = null) => new(declaration ?? EngineCertificates.Declaration, Home.Home, Podman, this, Runner)
    {
        IsElevated = IsElevated,
    };

    /// <inheritdoc />
    public string? Persistent(string name) => Values.GetValueOrDefault(name);

    /// <inheritdoc />
    public string? Session(string name) => Terminal.GetValueOrDefault(name) ?? Values.GetValueOrDefault(name);

    /// <inheritdoc />
    public void SetPersistent(string name, string value)
    {
        if (name == Refused)
        {
            throw new IOException("The registry refused the value.");
        }

        Writes.Add(name);
        if (name != Dropped)
        {
            Values[name] = value;
        }
    }

    /// <inheritdoc />
    public void Dispose() => Home.Dispose();

    private ProcessOutput Answer(RecordedProcessRun run)
    {
        if (run.FileName.EndsWith("wsl.exe", StringComparison.Ordinal))
        {
            return new ProcessOutput(0, Distributions);
        }

        run.FileName.ShouldBe(Podman);
        if (run.Arguments is ["system", "connection", "add", "--default", var name, "--tls-ca", var ca, "--tls-cert", var certificate, "--tls-key", var key, var uri])
        {
            var added = Connection(name, uri, isDefault: true);
            added["TLSCA"] = ca;
            added["TLSCert"] = certificate;
            added["TLSKey"] = LosesKey ? null : key;
            Connections.Clear();
            Connections.Add(added);
            return new ProcessOutput(0, string.Empty);
        }

        string.Join(' ', run.Arguments).ShouldBe("system connection list --format json");
        return new ProcessOutput(0, Printed ?? Connections.ToJsonString());
    }
}
