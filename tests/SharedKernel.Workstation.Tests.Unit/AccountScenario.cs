using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A host with the account <c>example</c>, whose shell and groups change as <c>usermod</c> is told.</summary>
[SupportedOSPlatform("linux")]
internal sealed class AccountScenario : IDisposable
{
    private readonly List<string> _memberships = ["1000"];

    /// <summary>Creates a host where the account uses bash and is only in its own group.</summary>
    public AccountScenario()
    {
        System.Write("etc/shells", "# Shells\n/bin/sh\n/usr/bin/example-shell\n/usr/bin/absent-shell\n/usr/bin/flat-shell\n")
            .Write("usr/bin/example-shell", string.Empty).Write("usr/bin/flat-shell", string.Empty).Write("usr/bin/unlisted-shell", string.Empty);
        File.SetUnixFileMode(System.PathOf("usr/bin/example-shell"), SystemScenario.Readable | UnixFileMode.UserExecute | UnixFileMode.OtherExecute);
        System.Reads = Answer;
        System.Changed = Change;
    }

    /// <summary>Gets the host.</summary>
    public SystemScenario System { get; } = new();

    /// <summary>Gets the numbers of the groups by name.</summary>
    public Dictionary<string, string> Groups { get; } = new() { ["render"] = "990", ["docker"] = "999", ["alias"] = "0" };

    /// <summary>Gets or sets what <c>id -u</c> prints.</summary>
    public string UserId { get; set; } = "1000\n";

    /// <summary>Gets or sets the login shell.</summary>
    public string Shell { get; set; } = "/bin/bash";

    /// <summary>Gets or sets the comment field of the account, which also holds its umask.</summary>
    public string Comment { get; set; } = "Example";

    /// <summary>Gets or sets the row of the account, or <see langword="null"/> for the usual one.</summary>
    public string? Row { get; set; }

    /// <summary>Creates the step.</summary>
    public AccountStep Step(string? shell = null, string[]? groups = null, string[]? acknowledged = null, string? umask = null) =>
        new(new AccountDeclaration(shell, groups, acknowledged, umask), System.Observer, System.Privileged) { SystemRoot = System.Root };

    /// <inheritdoc />
    public void Dispose() => System.Dispose();

    private ProcessOutput? Answer(RecordedProcessRun run) => (run.FileName, (string[])[.. run.Arguments]) switch
    {
        ("/usr/bin/id", ["-u"]) => new ProcessOutput(0, UserId),
        ("/usr/bin/id", ["-G", "--", "example"]) => new ProcessOutput(0, string.Join(' ', _memberships) + "\n"),
        ("/usr/bin/getent", ["passwd", "1000"]) => new ProcessOutput(0, Row ?? $"example:x:1000:1000:{Comment}:/home/example:{Shell}\n"),
        ("/usr/bin/getent", ["group", var name]) => Groups.TryGetValue(name, out var number)
            ? new ProcessOutput(0, $"{name}:x:{number}:\n")
            : new ProcessOutput(2, string.Empty),
        _ => null,
    };

    private void Change(string command)
    {
        switch (command.Split(' '))
        {
            case ["usermod", "-s", var shell, "example"]:
                Shell = shell;
                break;
            case ["usermod", "-c", var comment, "example"]:
                Comment = comment;
                break;
            case ["usermod", "-aG", var group, "example"]:
                _memberships.Add(Groups[group]);
                break;
        }
    }
}
