using SharedKernel.Backups.Restic;
using SharedKernel.Backups.Restic.Tests.Unit;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A Windows account with two WSL distributions.</summary>
internal sealed class WslBootScenario
{
    /// <summary>The security identifier of the account.</summary>
    public const string Sid = "S-1-5-21-1-2-3-1001";

    /// <summary>Gets the task of Task Scheduler.</summary>
    public FakeTaskStore Store { get; } = new();

    /// <summary>Gets the declared definition.</summary>
    public static string Declared => new WslBootTask("example-boot", Sid, @"PC\Operator", "Ubuntu-Test").Render();

    /// <summary>Gives Task Scheduler the declared task with one text replaced.</summary>
    public void Register(string declared, string registered, bool isProtected = true)
    {
        Declared.ShouldContain(declared, StringComparison.Ordinal);
        Store.Task = new RegisteredTask(Declared.Replace(declared, registered, StringComparison.Ordinal), true, isProtected);
    }

    /// <summary>Creates the step.</summary>
    public WslBootStep Step(string distribution = "ubuntu-test") => new(
        new WslBootDeclaration("example-boot"),
        distribution,
        new AccountTask(Sid, @"PC\Operator", Store),
        new ScriptedProcessRunner(static (_, _, _) => Task.FromResult(new ProcessOutput(0, "Other\r\nUbuntu-Test\r\n"))));
}
