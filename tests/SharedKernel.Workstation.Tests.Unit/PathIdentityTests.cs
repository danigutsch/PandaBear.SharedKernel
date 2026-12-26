using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests when two paths name one file.</summary>
[Trait(TestTraitNames.CapabilityName, "PowerShellProfile")]
[UnsupportedOSPlatform("windows")]
public sealed class PathIdentityTests
{
    [UnixTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Two_names_of_one_file_are_the_same_whatever_the_rule_for_case(bool ignoresCase)
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled("first", "text");
        File.CreateHardLink(home.PathOf("second"), home.PathOf("first"));

        // Act
        var isSame = PathIdentity.AreSame(home.PathOf("first"), home.PathOf("second"), ignoresCase);

        // Assert
        isSame.ShouldBeTrue();
    }

    [LinuxFact]
    public void Two_files_whose_names_differ_only_in_case_are_not_the_same()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled("name", "text").WithInstalled("NAME", "text");

        // Act
        var isSame = PathIdentity.AreSame(home.PathOf("name"), home.PathOf("NAME"), ignoresCase: true);

        // Assert
        isSame.ShouldBeFalse();
    }

    [UnixTheory]
    [InlineData("name", "name", false, true)]
    [InlineData("name", "NAME", false, false)]
    [InlineData("name", "NAME", true, true)]
    [InlineData("name", "other", true, false)]
    public void Names_of_missing_files_follow_the_rule_of_the_system(string first, string second, bool ignoresCase, bool expected)
    {
        // Arrange
        using HomeScenario home = new();

        // Act
        var isSame = PathIdentity.AreSame(home.PathOf(first), home.PathOf(second), ignoresCase);

        // Assert
        isSame.ShouldBe(expected);
    }
}
