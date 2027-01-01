namespace SharedKernel.CI.Tool.Tests.Conventions;

/// <summary>Guards that every <c>dotnet</c> child process starts through the shared description, which leaves no build process behind.</summary>
[TestScope(TestScope.Architecture)]
public static class DotnetStartConventionTests
{
    [Fact]
    public static void Dotnet_starts_through_the_shared_description()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();

        // Act
        var violations = DotnetStartScanner.FindFiles(root);

        // Assert
        violations.ShouldBe([], "use DotnetStartInfo of SharedKernel.Processes, so no MSBuild worker stays in memory");
    }

    [Theory]
    [InlineData("new ProcessStartInfo('~')", true)]
    [InlineData("ProcessStartInfo start = new('~', arguments)", true)]
    [InlineData("FileName = '~',", true)]
    [InlineData("new ProcessStartInfo(PathExecutableResolver.Default.Resolve('~'))", true)]
    [InlineData("new ProcessStartInfo(~)", true)]
    [InlineData("Process.Start('~', 'build')", true)]
    [InlineData("machine.Run('~', arguments, root, ct)", false)]
    [InlineData("new ProcessStartInfo('git')", false)]
    [InlineData("TestProcess.Run(PathExecutableResolver.Default.Resolve('~'), root, arguments, ct)", false)]
    public static void A_direct_start_is_recognized(string code, bool expected)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(code);
        var source = code.Replace('\'', '"').Replace("~", "dotnet", StringComparison.Ordinal);

        // Act
        var startsDirectly = DotnetStartScanner.StartsDirectly(source);

        // Assert
        startsDirectly.ShouldBe(expected);
    }
}
