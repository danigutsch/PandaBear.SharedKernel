namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="PipeNames"/> reads the pipes of Windows and the file of the helper.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
public sealed class PipeNamesTests
{
    [Theory]
    [InlineData(@"\\.\pipe\docker_engine", true)]
    [InlineData(@"\\.\pipe\Docker_Engine", true)]
    [InlineData(@"\\.\pipe\other\docker_engine", false)]
    [InlineData(@"\\.\pipe\docker_engine_linux", false)]
    public void Only_the_full_name_counts(string path, bool expected)
    {
        // Act
        var isThere = PipeNames.Has([@"\\.\pipe\example", path], "docker_engine");

        // Assert
        isThere.ShouldBe(expected);
    }

    [Theory]
    [InlineData("1234:5678", 1234)]
    [InlineData("1234:5678\r\n", 1234)]
    [InlineData("1234", null)]
    [InlineData("0:1", null)]
    [InlineData("-1:1", null)]
    [InlineData("", null)]
    public void The_file_of_the_helper_starts_with_the_process(string text, int? expected)
    {
        // Act
        var id = PipeNames.RecordedProcess(text);

        // Assert
        id.ShouldBe(expected);
    }
}
