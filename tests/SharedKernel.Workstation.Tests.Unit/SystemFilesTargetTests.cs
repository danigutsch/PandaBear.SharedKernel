namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which targets outside dconf the settings of <see cref="SystemFilesStep"/> can name.</summary>
[Trait(TestTraitNames.CapabilityName, "SystemFiles")]
public sealed class SystemFilesTargetTests
{
    private const string Policy = "/etc/example/policy.json";

    [Fact]
    public void A_target_that_is_named_exactly_is_accepted()
    {
        // Arrange
        SystemFilesDeclaration declaration = new([new SystemFileEntry("a", Policy)], otherTargets: [Policy]);

        // Act
        var step = IdleStep.Of(declaration);

        // Assert
        step.Name.ShouldBe("system-files");
        declaration.OtherTargets.ShouldBe([Policy]);
    }

    [Theory]
    [InlineData("/etc/example/other.json")]
    [InlineData("/etc/example/Policy.json")]
    [InlineData("/etc/example")]
    [InlineData("/etc/example/*")]
    public void Another_name_does_not_cover_a_target(string named)
    {
        // Arrange
        SystemFilesDeclaration declaration = new([new SystemFileEntry("a", Policy)], otherTargets: [named]);
        Action create = () => _ = IdleStep.Of(declaration);

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith(
            $"files[0].target {Policy} is not a keyfile, a lock, or a profile of dconf, so otherTargets must name it exactly.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/etc/sudoers.d/example")]
    [InlineData("/etc/systemd/system/example.service")]
    [InlineData("/etc/profile.d/example.sh")]
    public void A_name_does_not_permit_a_refused_place(string target)
    {
        // Arrange
        SystemFilesDeclaration declaration = new([new SystemFileEntry("a", target)], otherTargets: [target]);
        Action create = () => _ = IdleStep.Of(declaration);

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith($"files[0].target must not be {target}", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("example/policy.json")]
    [InlineData("/etc/example/../sudoers")]
    [InlineData("/etc//example")]
    [InlineData("/etc/example/")]
    [InlineData("/usr/lib/example")]
    [InlineData(null)]
    public void A_name_that_is_no_normalised_path_is_refused(string? named)
    {
        // Arrange
        SystemFilesDeclaration declaration = new([new SystemFileEntry("a", Policy)], otherTargets: [Policy, named!]);
        Action create = () => _ = IdleStep.Of(declaration);

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("otherTargets[1] must be an absolute path of a file below /etc.", StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_without_a_file_is_refused()
    {
        // Arrange
        SystemFilesDeclaration declaration = new([new SystemFileEntry("a", Policy)], otherTargets: [Policy, "/etc/example/gone.json"]);
        Action create = () => _ = IdleStep.Of(declaration);

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("otherTargets names /etc/example/gone.json, which is not the target of a file.", StringComparison.Ordinal);
    }
}
