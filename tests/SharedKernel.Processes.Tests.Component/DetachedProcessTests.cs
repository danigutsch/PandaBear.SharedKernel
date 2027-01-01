namespace SharedKernel.Processes.Tests.Component;

/// <summary>Tests the start of a program in a session of its own.</summary>
[Trait(TestTraitNames.CapabilityName, "Processes")]
public sealed class DetachedProcessTests
{
    [LinuxFact]
    public async Task A_detached_program_runs_in_its_own_session_and_in_the_given_directory()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var directory = new TemporaryDirectory();
        var result = Path.Combine(directory.Path, "result");

        // Act
        DetachedProcess.Start(["/bin/sh", "-c", "read -r _ _ _ _ _ session _ < /proc/$$/stat; echo \"$$ $session $PWD $1\" > draft; mv draft result", "sh", "two words"], directory.Path);

        // Assert
        while (!File.Exists(result))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), ct);
        }

        var line = await File.ReadAllTextAsync(result, ct);
        var words = line.TrimEnd('\n').Split(' ', 3);
        words[1].ShouldBe(words[0], "the program must lead its own session");
        words[2].ShouldBe(directory.Path + " two words");
    }
}
