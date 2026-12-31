using System.Text.Json;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests the request to Windows PowerShell and how its answer is read. No test calls a real Task Scheduler.</summary>
[Trait(TestTraitNames.CapabilityName, "WindowsBackupTask")]
public sealed class TaskSchedulerStoreTests
{
    private const string RequestVariable = "SHAREDKERNEL_BACKUPS_TASK_REQUEST";

    private const string Reply = $$$"""
        {"Xml":"<Task />","Access":{"Owner":"S-1-5-32-544","Protected":true,"Rules":[
          {"Sid":"S-1-5-18","Mask":268435456,"Allow":true},{"Sid":"S-1-5-32-544","Mask":2032127,"Allow":true},{"Sid":"{{{WindowsTaskScenario.Sid}}}","Mask":1179817,"Allow":true}]}}
        """;

    [Theory]
    [InlineData(false, 0x32)]
    [InlineData(true, 0x34)]
    public async Task A_registration_passes_its_values_as_data_and_closes_the_access(bool update, int flags)
    {
        // Arrange
        var runner = ScriptedProcessRunner.Returning(new ProcessOutput(0, string.Empty));
        var store = TaskStores.Create(runner);

        // Act
        await store.Register("<Task>declared</Task>", update, TestContext.Current.CancellationToken);

        // Assert
        var run = runner.Runs.ShouldHaveSingleItem();
        run.Arguments.Take(3).ShouldBe(["-NoProfile", "-NonInteractive", "-Command"]);
        run.Arguments[3].ShouldNotContain("Example backup", StringComparison.Ordinal);
        using var request = JsonDocument.Parse(run.StartInfo.Environment[RequestVariable]!);
        request.RootElement.GetProperty("Xml").GetString().ShouldBe("<Task>declared</Task>");
        request.RootElement.GetProperty("Flags").GetInt32().ShouldBe(flags);
        request.RootElement.GetProperty("Security").GetString().ShouldBe($"O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;{WindowsTaskScenario.Sid})");
    }

    [WindowsFact]
    public async Task An_update_closes_the_access_of_an_existing_task()
    {
        // Arrange
        var runner = new ExistingTaskRunner();
        var store = TaskStores.Create(runner);

        // Act
        await store.Register("<Task />", update: true, TestContext.Current.CancellationToken);

        // Assert
        runner.AccessRules.ShouldBe($"16 O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;{WindowsTaskScenario.Sid})");
    }

    [Fact]
    public async Task A_task_with_the_expected_access_is_protected()
    {
        // Arrange
        var store = TaskStores.Create(ScriptedProcessRunner.Returning(new ProcessOutput(0, Reply)));

        // Act
        var task = await store.Read(TestContext.Current.CancellationToken);

        // Assert
        task.ShouldBe(new RegisteredTask("<Task />", true, true));
    }

    [Theory]
    [InlineData("S-1-1-0", false)]
    [InlineData(WindowsTaskScenario.Sid, true)]
    public async Task A_task_of_another_owner_is_not_protected(string owner, bool isKnown)
    {
        // Arrange
        var reply = Reply.Replace("\"Owner\":\"S-1-5-32-544\"", $"\"Owner\":\"{owner}\"", StringComparison.Ordinal);
        var store = TaskStores.Create(ScriptedProcessRunner.Returning(new ProcessOutput(0, reply)));

        // Act
        var task = await store.Read(TestContext.Current.CancellationToken);

        // Assert
        task.ShouldBe(new RegisteredTask("<Task />", isKnown, false));
    }

    [Fact]
    public async Task A_missing_task_is_reported_as_missing()
    {
        // Arrange
        var store = TaskStores.Create(ScriptedProcessRunner.Returning(new ProcessOutput(0, "null")));

        // Act
        var task = await store.Read(TestContext.Current.CancellationToken);

        // Assert
        task.ShouldBeNull();
    }

    [Theory]
    [InlineData(0, "secret-text")]
    [InlineData(0, """{"Xml":"secret-text"}""")]
    [InlineData(1, "secret-text")]
    public async Task A_failure_is_refused_without_the_output(int exitCode, string output)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(output);
        var store = TaskStores.Create(ScriptedProcessRunner.Returning(new ProcessOutput(exitCode, output, output)));
        Func<Task> read = async () => await store.Read(TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.ToString().ShouldNotContain("secret-text", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_shell_that_does_not_end_is_a_refusal()
    {
        // Arrange
        var store = TaskStores.Create(ScriptedProcessRunner.Throwing(new TimeoutException()));
        Func<Task> read = async () => await store.Read(TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("did not end in time", StringComparison.Ordinal);
    }
}
