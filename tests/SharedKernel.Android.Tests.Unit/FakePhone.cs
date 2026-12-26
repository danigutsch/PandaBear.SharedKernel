using System.Diagnostics;
using System.Text;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>
/// adb and the phones it knows, without a process of adb. Scripts run in <c>/bin/sh</c> of this machine, where functions stand in for the commands of
/// Android and the paths of <see cref="Settings"/> lie in a temporary directory. Package commands go to <see cref="Packages"/>.
/// </summary>
internal sealed class FakePhone : IDisposable
{
    /// <summary>The serial that adb lists.</summary>
    public const string Transport = "fixture-usb";
    /// <summary>The serial that the phone reports.</summary>
    public const string Hardware = "fixture-hardware";

    private const string Commands = """
        getprop() { [ "$1" != ro.serialno ] || printf 'fixture-hardware\n'; }
        input() { :; }
        sleep() { :; }
        am() { printf 'Status: %s\n' "$opened"; }

        """;

    private readonly TemporaryDirectory _files = new();

    /// <summary>Creates a phone that is attached.</summary>
    public FakePhone()
    {
        Settings = new ObtainiumSettings { MirrorDirectory = Path.Combine(_files.Path, "mirror"), ImportFile = Path.Combine(_files.Path, "download/import.json") };
        Directory.CreateDirectory(Settings.MirrorDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(Settings.ImportFile)!);
        Client = new AdbClient(Path.Combine(_files.Path, "adb"), Run);
    }

    /// <summary>Gets the client under test.</summary>
    public AdbClient Client { get; }

    /// <summary>Gets settings whose paths lie on this machine.</summary>
    public ObtainiumSettings Settings { get; }

    /// <summary>Gets the packages of the phone.</summary>
    public FakePackages Packages { get; } = new();

    /// <summary>Gets the lines of <c>adb devices</c>.</summary>
    public List<string> Attached { get; } = [$"{Transport}\tdevice"];

    /// <summary>Gets the endpoints that accept a connection.</summary>
    public HashSet<string> Reachable { get; } = [];

    /// <summary>Gets the hardware serials that differ from <see cref="Hardware"/>, by transport.</summary>
    public Dictionary<string, string> OtherHardware { get; } = [];

    /// <summary>Gets the argument lists of all calls.</summary>
    public List<string[]> Calls { get; } = [];

    /// <summary>Gets the links that the phone opened.</summary>
    public List<string> Links { get; } = [];

    /// <summary>Gets or sets the output of <c>adb mdns services</c>.</summary>
    public string Services { get; set; } = string.Empty;

    /// <summary>Gets or sets what the phone does with a link.</summary>
    public Action<string> OnLink { get; set; } = static _ => { };

    /// <summary>Gets or sets the answer of the phone when it opens a link.</summary>
    public string OpenStatus { get; set; } = "ok";

    /// <summary>Gets or sets shell functions that stand in for further commands of the phone.</summary>
    public string StandIns { get; set; } = string.Empty;

    /// <summary>Gets or sets a change of the answer to a script.</summary>
    public Func<string, CapturedProcessOutput, CapturedProcessOutput> Rewrite { get; set; } = static (_, output) => output;

    /// <summary>Opens the attached phone.</summary>
    public async Task<AdbDevice> Open() => await Client.Open(AdbSerial.Create(Transport).ShouldBeSuccess(), TestContext.Current.CancellationToken);

    /// <summary>Selects a phone.</summary>
    public async Task<PhoneSelection> Select(AdbSettings settings, string? serial = null, bool connect = true) =>
        await Client.Select(settings, serial is null ? null : AdbSerial.Create(serial).ShouldBeSuccess(), connect, TestContext.Current.CancellationToken);

    /// <summary>Reads the apps of Obtainium.</summary>
    public async Task<ObtainiumMirror> ReadMirror() => await ObtainiumMirror.Read(await Open(), Settings, TestContext.Current.CancellationToken);

    /// <summary>Stores the record that Obtainium keeps for an app.</summary>
    public void Track(string id, string json) => File.WriteAllText(Path.Combine(Settings.MirrorDirectory, id + ".json"), json);

    /// <inheritdoc />
    public void Dispose() => _files.Dispose();

    private static CapturedProcessOutput Answer(string output, int exitCode = 0, string error = "") => new(exitCode, Encoding.UTF8.GetBytes(output), error);

    private async Task<CapturedProcessOutput> Run(ProcessStartInfo startInfo, ReadOnlyMemory<byte> input, int maxOutputBytes, CancellationToken cancellationToken)
    {
        string[] arguments = [.. startInfo.ArgumentList];
        Calls.Add(arguments);
        return arguments switch
        {
            ["devices"] => Answer("List of devices attached\n" + string.Concat(Attached.Select(static line => line + "\n"))),
            ["mdns", "services"] => Answer(Services),
            ["connect", var endpoint] => Connect(endpoint),
            ["-s", var serial, "get-state"] => Attached.Contains($"{serial}\tdevice") ? Answer("device\n") : Answer(string.Empty, 1, "error: device not found"),
            ["-s", var serial, "shell", "-T", "getprop ro.serialno"] => Answer(OtherHardware.GetValueOrDefault(serial, Hardware) + "\n"),
            ["-s", _, "shell", "-T", var script] => Rewrite(script, await Shell(script, input, maxOutputBytes, cancellationToken)),
            _ => throw new InvalidOperationException("The fake adb does not know this call."),
        };
    }

    private CapturedProcessOutput Connect(string endpoint)
    {
        if (Reachable.Contains(endpoint))
        {
            Attached.Add($"{endpoint}\tdevice");
        }

        return Answer("done\n");
    }

    private async Task<CapturedProcessOutput> Shell(string script, ReadOnlyMemory<byte> input, int maxOutputBytes, CancellationToken cancellationToken)
    {
        if (Packages.Answer(script, Encoding.UTF8.GetString(input.Span)) is { } answer)
        {
            return answer;
        }

        ProcessStartInfo shell = new("/bin/sh") { UseShellExecute = false };
        shell.ArgumentList.Add("-c");
        shell.ArgumentList.Add($"opened='{OpenStatus}'\n" + Commands + StandIns + "\n" + script);
        var output = await new BoundedProcessRunner().Capture(shell, input, maxOutputBytes, 4096, cancellationToken);
        if (script.Contains("am start", StringComparison.Ordinal))
        {
            var link = Encoding.UTF8.GetString(input.Span).Split('\n')[1];
            Links.Add(link);
            OnLink(link);
        }

        return output;
    }
}
