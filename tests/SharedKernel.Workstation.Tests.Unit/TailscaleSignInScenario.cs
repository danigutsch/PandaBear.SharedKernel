namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A host with Tailscale that waits for its sign-in.</summary>
internal sealed class TailscaleSignInScenario
{
    /// <summary>The address that a person opens.</summary>
    public const string Address = "https://login.example.invalid/a/1";

    /// <summary>Creates the host.</summary>
    public TailscaleSignInScenario() => Runner = new ScriptedProcessRunner((startInfo, forward, _) => Task.FromResult(string.Join(' ', startInfo.ArgumentList) switch
    {
        "status --json" => new ProcessOutput(0, Status ?? $$"""{ "BackendState": "{{(IsSignedIn ? "Running" : "NeedsLogin")}}" }"""),
        "debug prefs" => new ProcessOutput(0, Preferences),
        var arguments => SignIn(arguments, forward!),
    }));

    /// <summary>Gets or sets whether the host is signed in.</summary>
    public bool IsSignedIn { get; set; }

    /// <summary>Gets or sets whether a sign-in that succeeds changes nothing.</summary>
    public bool StaysSignedOut { get; set; }

    /// <summary>Gets or sets the exit code of a sign-in.</summary>
    public int ExitCode { get; set; }

    /// <summary>Gets or sets the state that Tailscale prints instead of the real one.</summary>
    public string? Status { get; set; }

    /// <summary>Gets or sets the preferences of Tailscale.</summary>
    public string Preferences { get; set; } = """{ "ControlURL": "https://control.example.invalid", "ForceDaemon": true }""";

    /// <summary>Gets or sets the lines that the sign-in prints.</summary>
    public string[] Printed { get; set; } = ["", "To authenticate, visit:", "", $"\t{Address}", ""];

    /// <summary>Gets the arguments of the sign-ins.</summary>
    public List<string> SignIns { get; } = [];

    /// <summary>Gets the lines that a person saw.</summary>
    public List<string> Lines { get; } = [];

    /// <summary>Gets the addresses for the browser.</summary>
    public List<string> Addresses { get; } = [];

    /// <summary>Gets the runner of the host.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Creates the step.</summary>
    public TailscaleSignInStep Step(bool isWindows = true, bool isInstalled = true) => new(isInstalled ? "tailscale" : null, isWindows, Runner, Runner, (line, address) =>
    {
        Lines.Add(line);
        if (address is not null)
        {
            Addresses.Add(address.AbsoluteUri);
        }
    });

    /// <summary>Creates the host that the steps get.</summary>
    public WorkstationHost Host(bool isWindows = false, bool isLinux = false, bool isElevated = false) => new()
    {
        IsWindows = isWindows,
        IsLinux = isLinux,
        IsElevated = isElevated,
        Observer = Runner,
        Home = string.Empty,
        Account = "example",
        RuntimeDirectory = null,
        FindPodman = static () => null,
        OpenPowerStore = static _ => throw new InvalidOperationException("The host has no power schemes."),
        Changer = Runner,
        FindTailscale = static () => "tailscale",
        OpenAddress = address => Addresses.Add(address.AbsoluteUri),
    };

    private ProcessOutput SignIn(string arguments, TextWriter forward)
    {
        SignIns.Add(arguments);
        foreach (var line in Printed)
        {
            forward.WriteLine(line);
        }

        IsSignedIn = ExitCode == 0 && !StaysSignedOut;
        return new ProcessOutput(ExitCode, string.Empty);
    }
}
