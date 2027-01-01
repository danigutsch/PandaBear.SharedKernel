namespace SharedKernel.Processes.Tests.Component;

/// <summary>Tests the description of a <c>dotnet</c> run that leaves no build process behind.</summary>
public sealed class DotnetStartInfoTests
{
    [Fact]
    public void A_run_gets_its_arguments_and_no_build_server()
    {
        // Act
        var startInfo = DotnetStartInfo.Create(".", ["build", "My App.csproj"]);

        // Assert
        Path.IsPathFullyQualified(startInfo.FileName).ShouldBeTrue();
        startInfo.WorkingDirectory.ShouldBe(Path.GetFullPath("."));
        startInfo.ArgumentList.ToArray().ShouldBe(["build", "My App.csproj"]);
        startInfo.Environment["MSBUILDDISABLENODEREUSE"].ShouldBe("1");
        startInfo.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"].ShouldBe("false");
        startInfo.Environment["UseSharedCompilation"].ShouldBe("false");
    }

    [Fact]
    public void A_build_of_many_projects_keeps_the_compiler_server()
    {
        // Arrange
        var inherited = Environment.GetEnvironmentVariable("UseSharedCompilation");

        // Act
        var startInfo = DotnetStartInfo.CreateWithCompilerServer(".", []);

        // Assert
        startInfo.Environment["MSBUILDDISABLENODEREUSE"].ShouldBe("1");
        startInfo.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"].ShouldBe("false");
        startInfo.Environment.TryGetValue("UseSharedCompilation", out var compilerServer);
        compilerServer.ShouldBe(inherited);
    }

    [Theory]
    [InlineData("dotnet", true)]
    [InlineData("/usr/share/dotnet/dotnet", true)]
    [InlineData("dotnet.exe", true)]
    [InlineData("dotnet-ef", false)]
    [InlineData("/usr/share/dotnet/git", false)]
    public void The_program_is_recognized_by_its_file_name(string fileName, bool expected)
    {
        // Act
        var isDotnet = DotnetStartInfo.IsDotnet(fileName);

        // Assert
        isDotnet.ShouldBe(expected);
    }
}
