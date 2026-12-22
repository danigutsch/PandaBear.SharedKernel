using System.Runtime.Versioning;

namespace SharedKernel.Secrets.Age.Tests.Unit;

/// <summary>
/// An age adapter over a fake process runner in a named state, with a temporary directory for the identity file it may create.
/// It deletes the directory on disposal and never asserts.
/// </summary>
internal sealed class ProcessAgeToolScenario : IDisposable
{
    /// <summary>The absolute path the adapter is given for the age program.</summary>
    public const string AgeProgram = "/usr/bin/age";

    /// <summary>The absolute path the adapter is given for the age-keygen program.</summary>
    public const string KeygenProgram = "/usr/bin/age-keygen";

    private readonly TemporaryDirectory directory = new();

    private ProcessAgeToolScenario(Func<string, FakeToolRunner> createRunner)
    {
        IdentityPath = Path.Combine(directory.Path, "id.txt");
        Runner = createRunner(IdentityPath);
        Tool = new ProcessAgeTool(Runner, AgeProgram, KeygenProgram);
    }

    /// <summary>Gets the adapter under test.</summary>
    public ProcessAgeTool Tool { get; }

    /// <summary>Gets the runner that answers for the programs and records the requests.</summary>
    public FakeToolRunner Runner { get; }

    /// <summary>Gets the path of an identity file in the scenario's directory; no file exists there yet.</summary>
    public string IdentityPath { get; }

    /// <summary>Gets a reference to the file at <see cref="IdentityPath" />.</summary>
    public AgeIdentityRef IdentityFile => AgeIdentityRef.Create(IdentityPath).ShouldBeSuccess();

    /// <summary>Starts with programs that exit with 0 and print the given text.</summary>
    /// <param name="standardOutput">What the programs print on standard output.</param>
    /// <param name="standardError">What the programs print on standard error.</param>
    public static ProcessAgeToolScenario Succeeding(string standardOutput = "", string standardError = "") =>
        new(_ => FakeToolRunner.Succeeding(standardOutput, standardError));

    /// <summary>Starts with programs that exit with <paramref name="exitCode" /> and print <paramref name="standardError" />.</summary>
    /// <param name="exitCode">The exit code.</param>
    /// <param name="standardError">What the programs print on standard error.</param>
    public static ProcessAgeToolScenario Failing(int exitCode, string standardError) =>
        new(_ => FakeToolRunner.Failing(exitCode, standardError));

    /// <summary>Starts with a runner that cannot start a program and throws <paramref name="exception" />.</summary>
    /// <param name="exception">The exception the runner throws.</param>
    public static ProcessAgeToolScenario Throwing(Exception exception) => new(_ => FakeToolRunner.Throwing(exception));

    /// <summary>Starts with an age-keygen that writes the identity file readable by others and prints a valid public key.</summary>
    [UnsupportedOSPlatform("windows")]
    public static ProcessAgeToolScenario KeygenLeavingTheFileReadableByOthers() =>
        new(path => new FakeToolRunner(_ =>
        {
            File.WriteAllText(path, "key");
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);
            return FakeToolRunner.Result(0, string.Empty, $"Public key: {TestRecipients.First}\n");
        }));

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();
}
