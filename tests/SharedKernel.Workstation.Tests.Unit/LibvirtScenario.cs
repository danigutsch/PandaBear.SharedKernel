namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A host with libvirt and one network named <see cref="Network"/>.</summary>
internal sealed class LibvirtScenario : IDisposable
{
    /// <summary>The name of the network.</summary>
    public const string Network = "example-net";

    private const string Id = "11111111-2222-3333-4444-555555555555";
    private readonly TemporaryDirectory _root = new();

    /// <summary>Creates a host whose network runs and starts by itself.</summary>
    public LibvirtScenario()
    {
        Runner = ScriptedProcessRunner.Answering(Answer);
        Write("usr/bin/virsh");
    }

    /// <summary>Gets the runner of the host.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets or sets whether libvirt knows the network.</summary>
    public bool Exists { get; set; } = true;

    /// <summary>Gets or sets whether the network runs.</summary>
    public bool Active { get; set; } = true;

    /// <summary>Gets or sets whether the network starts by itself.</summary>
    public bool Autostart { get; set; } = true;

    /// <summary>Gets or sets whether the network has a stored definition.</summary>
    public bool Persistent { get; set; } = true;

    /// <summary>Gets the identities of the guests.</summary>
    public List<string> Guests { get; } = [];

    /// <summary>Gets or sets what happens when the autostart is turned off.</summary>
    public Action AfterAutostart { get; set; } = static () => { };

    /// <summary>Gets the changing commands so far.</summary>
    public string[] Changes =>
        [.. Runner.Runs.Where(static run => !run.Arguments.Contains("--readonly")).Select(static run => string.Join(' ', run.Arguments.Skip(2)))];

    /// <summary>Creates the step for this host.</summary>
    public LibvirtNetworksStep Step() => new(new LibvirtNetworksDeclaration("qemu:///system", [Network]), Runner) { SystemRoot = _root.Path };

    /// <summary>Writes an empty file of the system.</summary>
    public void Write(string path)
    {
        var file = Path.Combine(_root.Path, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, string.Empty);
    }

    /// <summary>Removes the client of libvirt.</summary>
    public void RemoveClient() => File.Delete(Path.Combine(_root.Path, "usr/bin/virsh"));

    /// <inheritdoc />
    public void Dispose() => _root.Dispose();

    private ProcessOutput Answer(RecordedProcessRun run)
    {
        run.FileName.ShouldBe("/usr/bin/virsh");
        run.Arguments.Take(2).ShouldBe(["--connect", "qemu:///system"]);
        var command = string.Join(' ', run.Arguments.Skip(2).Where(static argument => argument != "--readonly"));
        return new ProcessOutput(0, command switch
        {
            "net-list --all --name" => Exists ? Network + "\n\n" : "\n",
            "net-uuid " + Network => Id + "\n\n",
            "net-list --uuid" => Listed(Active),
            "net-list --all --autostart --uuid" => Listed(Autostart),
            "net-list --all --persistent --uuid" => Listed(Persistent),
            "list --all --uuid" => string.Join('\n', Guests) + "\n",
            "net-autostart " + Id + " --disable" => Change(() =>
            {
                Autostart = false;
                AfterAutostart();
            }),
            "net-destroy " + Id => Change(() => Active = false),
            _ => throw new InvalidOperationException($"virsh got {command}."),
        });
    }

    private static string Listed(bool isListed) => isListed ? Id + "\n\n" : "\n";

    private static string Change(Action change)
    {
        change();
        return string.Empty;
    }
}
