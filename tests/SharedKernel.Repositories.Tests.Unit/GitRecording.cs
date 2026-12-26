using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>A program that records its arguments and environment and then runs the real Git.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class GitRecording
{
    private readonly string _calls;
    private readonly string _environments;

    /// <summary>Writes the program into a directory.</summary>
    public GitRecording(string directory)
    {
        Program = Path.Join(directory, "git");
        _calls = Path.Join(directory, "calls");
        _environments = Path.Join(directory, "environments");
        var git = PathExecutableResolver.Default.Resolve("git");
        FakeExecutable.WriteScript(Program,
            $"""
            printf '%s\n' "$*" >> {FakeExecutable.Quote(_calls)}
            env >> {FakeExecutable.Quote(_environments)}
            exec {FakeExecutable.Quote(git)} "$@"

            """);
    }

    /// <summary>Gets the path of the program.</summary>
    public string Program { get; }

    /// <summary>Returns the arguments of every call as one line each.</summary>
    public string[] Calls() => File.ReadAllLines(_calls);

    /// <summary>Returns the environment lines of all calls.</summary>
    public string[] Environments() => File.ReadAllLines(_environments);
}
