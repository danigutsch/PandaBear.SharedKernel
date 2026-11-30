namespace SharedKernel.Versioning.Tests;

/// <summary>Guards the environment and the clone permissions that <c>verify-consumer</c> gives the commands it runs.</summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.VersioningCapability)]
public sealed class ConsumerVerificationEnvironmentTests
{
    private const string Recipe = "consumer-recipe.json";

    private const string BuildServerProbe =
        "echo \"shared=$UseSharedCompilation reuse=$MSBUILDDISABLENODEREUSE server=$DOTNET_CLI_USE_MSBUILD_SERVER\"";

    private const string BuildServersOff = "shared=false reuse=1 server=false";

    [Fact]
    public async Task The_command_runs_without_build_servers_and_with_the_package_folder_spelled_as_nuget_writes_it()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scope = new ConsumerVerificationScope();
        await scope.Commit(ct);

        // Act
        var result = await scope.Verify(ConsumerVerificationScope.Probe("; " + BuildServerProbe), ct);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Error.ShouldContain(BuildServersOff, userMessage: "a build in the clone leaves no compiler server or MSBuild node behind");
        var scratch = Path.GetFileName(ConsumerVerificationScope.ScratchDirectory(result.Error));
        result.Error.ShouldMatch(
            "(?m)^packages=.*" + scratch + @"[\\/]packages[\\/]\r?$",
            "NuGet records the folder with its trailing separator, so the same spelling keeps a second restore a no-op");
    }

    [Fact]
    public async Task Every_recipe_step_runs_without_build_servers()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scope = new ConsumerVerificationScope();
        scope.WriteFile(Recipe, $$"""
            [
              ["git", "-c", "alias.probe=!echo first; {{BuildServerProbe.Replace("\"", "\\\"", StringComparison.Ordinal)}}", "probe"],
              ["git", "-c", "alias.probe=!echo second; {{BuildServerProbe.Replace("\"", "\\\"", StringComparison.Ordinal)}}", "probe"]
            ]
            """);
        await scope.Commit(ct);

        // Act
        var result = await scope.VerifyRecipe(Recipe, ct);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        var lines = result.Error.ReplaceLineEndings("\n");
        lines.ShouldContain("first\n" + BuildServersOff + "\n", userMessage: "a step such as a restore needs no env prefix of its own");
        lines.ShouldContain("second\n" + BuildServersOff + "\n", userMessage: "every step gets the variables, not only the first");
    }

    [Fact]
    public async Task A_umask_that_hides_the_clone_from_other_users_stays_pending_without_running_the_command()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var ct = TestContext.Current.CancellationToken;
        using var scope = new ConsumerVerificationScope();
        await scope.Commit(ct);
        string[] arguments =
        [
            "verify-consumer", "--candidate", scope.Manifest, "--repo-root", scope.Root, "--", .. ConsumerVerificationScope.Probe(),
        ];

        // Act
        var restricted = await VersioningToolProcess.Run(scope.Root, arguments, Environment.GetEnvironmentVariable("PATH")!, ct, umask: "077");
        var restrictedEvidence = scope.Evidence;
        var readable = await VersioningToolProcess.Run(scope.Root, arguments, Environment.GetEnvironmentVariable("PATH")!, ct, umask: "022");

        // Assert
        restricted.ExitCode.ShouldBe(2, restricted.Error);
        restricted.Error.ShouldContain("umask 0077", userMessage: "the message names the umask that was found");
        restricted.Error.ShouldContain("umask 022", userMessage: "the message says how to run it");
        restricted.Error.ShouldNotContain("packages=", userMessage: "nothing runs in a clone that containers cannot read");
        restrictedEvidence["consumerCompatibility"]!.GetValue<string>().ShouldBe("pending");
        restrictedEvidence["reason"]!.GetValue<string>().ShouldContain("umask", StringComparison.Ordinal);
        readable.ExitCode.ShouldBe(0, readable.Error);
        scope.Evidence["consumerCompatibility"]!.GetValue<string>().ShouldBe("passed");
    }
}
