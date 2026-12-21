using SharedKernel.Processes;
using SharedKernel.Testing;

namespace SharedKernel.Sandbox.Containers.Tests.Integration;

/// <summary>A program that stands in for Podman and fails in a chosen way.</summary>
internal sealed class ScriptedPodman : IExecutableResolver, IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly string _calls;

    /// <summary>Creates the program.</summary>
    /// <param name="info">What the check of the engine does, as a shell script.</param>
    /// <param name="run">What running a container does.</param>
    /// <param name="inspect">What asking how the container ended does.</param>
    /// <param name="remove">What removing a container does.</param>
    /// <param name="image">What asking for an image does.</param>
    /// <param name="pull">What downloading an image does.</param>
    public ScriptedPodman(string info = "echo true; echo /tmp", string run = "exit 0", string inspect = "echo exited 0", string remove = "exit 0", string image = "exit 0", string pull = "exit 0")
    {
        _calls = Path.Join(_directory.Path, "calls");
        Program = Path.Join(_directory.Path, "podman");
        File.WriteAllText(Program, $"""
            #!/bin/sh
            shift
            echo "$1" >> '{_calls}'
            case "$1" in
            info) {info} ;;
            run) {run} ;;
            inspect) {inspect} ;;
            rm) {remove} ;;
            image) {image} ;;
            pull) {pull} ;;
            esac
            """);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        Command = new SandboxCommand("example.com/tools@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", ["tool"], _directory.Path, _directory.Path);
    }

    /// <summary>Gets a valid command.</summary>
    public SandboxCommand Command { get; }

    /// <summary>Gets the commands that the program was started with.</summary>
    public IEnumerable<string> Calls => File.Exists(_calls) ? File.ReadAllLines(_calls) : [];

    private string Program { get; }

    /// <inheritdoc />
    public string? Find(string command) => command == "podman" ? Program : null;

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
