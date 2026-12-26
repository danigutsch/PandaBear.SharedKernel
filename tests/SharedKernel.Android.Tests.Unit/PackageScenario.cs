using System.Text;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>A phone with three preinstalled packages, and a state directory.</summary>
internal sealed class PackageScenario : IDisposable
{
    /// <summary>A package of the phone.</summary>
    public const string First = "com.example.first";

    /// <summary>A package of the phone.</summary>
    public const string Second = "com.example.second";

    /// <summary>A package of the phone.</summary>
    public const string Third = "com.example.third";

    private readonly TemporaryDirectory _files = new();
    private readonly InvariantStringWriter _output = new();

    /// <summary>Creates a phone whose second package has an explicit state.</summary>
    public PackageScenario()
    {
        Packages.System[First] = (true, 0);
        Packages.System[Second] = (true, 1);
        Packages.System[Third] = (true, 0);
    }

    /// <summary>Gets the phone.</summary>
    public FakePhone Phone { get; } = new();

    /// <summary>Gets the packages of the phone.</summary>
    public FakePackages Packages => Phone.Packages;

    /// <summary>Gets the state directory, which does not exist at first.</summary>
    public string State => Path.Combine(_files.Path, "state");

    /// <summary>Gets the receipt.</summary>
    public string Receipt => Path.Combine(State, "phone-packages.json");

    /// <summary>Gets the report.</summary>
    public string Output => _output.ToString();

    /// <summary>Reports the pending packages.</summary>
    public async Task<int> Preview(PackageAction action, params string[] packages) => await Run(action, apply: false, packages);

    /// <summary>Changes the packages.</summary>
    public async Task<int> Apply(PackageAction action, params string[] packages) => await Run(action, apply: true, packages);

    /// <summary>Expects that a change fails.</summary>
    public async Task<InvalidOperationException> Refuse(PackageAction action, params string[] packages)
    {
        Func<Task> act = async () => await Apply(action, packages);
        return await act.ShouldThrow<InvalidOperationException>();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _output.Dispose();
        _files.Dispose();
        Phone.Dispose();
    }

    private async Task<int> Run(PackageAction action, bool apply, string[] packages) => await new PackageChanges(Phone.Client, new PackageChangeRequest
    {
        Action = action,
        List = PackageList.Parse(Encoding.UTF8.GetBytes("# reviewed\n" + string.Join('\n', packages))),
        Serial = AdbSerial.Create(FakePhone.Transport).ShouldBeSuccess(),
        HardwareSerial = AdbSerial.Create(FakePhone.Hardware).ShouldBeSuccess(),
        StateDirectory = State,
        Apply = apply,
    }).Run(_output, TestContext.Current.CancellationToken);
}
