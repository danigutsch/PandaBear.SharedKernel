using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A dconf database in memory behind the arguments of the real program.</summary>
[SupportedOSPlatform("linux")]
internal sealed class FakeDconf : IDisposable
{
    private readonly TemporaryDirectory _system = new();

    /// <summary>Creates an empty database, with the program installed.</summary>
    public FakeDconf()
    {
        Directory.CreateDirectory(Path.Join(_system.Path, "usr/bin"));
        File.WriteAllText(Path.Join(_system.Path, "usr/bin/dconf"), string.Empty);
        Runner = ScriptedProcessRunner.Answering(Answer);
    }

    /// <summary>Gets the values by key.</summary>
    public Dictionary<string, string> Values { get; } = [];

    /// <summary>Gets what runs the program.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets or sets how the database prints a written value.</summary>
    public Func<string, string> Print { get; set; } = static value => value;

    /// <summary>Gets or sets a failure of every write.</summary>
    public ProcessOutput? Refusal { get; set; }

    /// <summary>Gets the arguments of every write.</summary>
    public string[][] Writes => [.. Runner.Runs.Select(static run => run.Arguments.ToArray()).Where(static arguments => arguments[0] == "write")];

    /// <summary>Removes the program.</summary>
    public void Uninstall() => File.Delete(Path.Join(_system.Path, "usr/bin/dconf"));

    /// <summary>Creates the step.</summary>
    public DconfStep Step(params (string Key, string Value)[] settings) =>
        new(new DconfDeclaration(settings.ToDictionary(static setting => setting.Key, static setting => setting.Value)), Runner) { SystemRoot = _system.Path };

    /// <inheritdoc />
    public void Dispose() => _system.Dispose();

    private ProcessOutput Answer(RecordedProcessRun run)
    {
        run.FileName.ShouldBe("/usr/bin/dconf");
        switch ((string[])[.. run.Arguments])
        {
            case ["read", var key]:
                return new ProcessOutput(0, Values.TryGetValue(key, out var present) ? present + "\n" : string.Empty);
            case ["write", _, _] when Refusal is { } refusal:
                return refusal;
            case ["write", var key, var value]:
                Values[key] = Print(value);
                return new ProcessOutput(0, string.Empty);
            default:
                throw new InvalidOperationException("dconf does not have these arguments.");
        }
    }
}
