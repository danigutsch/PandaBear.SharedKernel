using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests what is reported about a token file without reading it.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class TokenFileInspectionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 10, 30, 5, TimeSpan.Zero);

    [UnixFact]
    public void A_missing_file_is_a_problem()
    {
        // Arrange
        using var home = new TemporaryHome();

        // Act
        var findings = TokenFilePath.Inspect(Path.Combine(home.Path, "store", "token"), home.Path, maxAge: null, Now);

        // Assert
        var finding = findings.ShouldHaveSingleItem();
        finding.IsProblem.ShouldBeTrue();
        finding.Message.ShouldContain("does not exist", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData(10, false, "last written 00:10:00 ago")]
    [InlineData(90, true, "a refresh was missed")]
    [InlineData(-10, true, "last written in the future")]
    public void The_age_shows_a_missed_refresh(int minutes, bool isProblem, string expected)
    {
        // Arrange
        using var home = new TemporaryHome();
        var path = home.WriteToken(Now.AddMinutes(-minutes));

        // Act
        var findings = TokenFilePath.Inspect(path, home.Path, TimeSpan.FromHours(1), Now);

        // Assert
        findings.Count.ShouldBe(3);
        findings[2].IsProblem.ShouldBe(isProblem);
        findings[2].Message.ShouldContain(expected, StringComparison.Ordinal);
    }

    [UnixFact]
    public void Modes_that_let_others_in_are_problems()
    {
        // Arrange
        using var home = new TemporaryHome();
        var path = home.WriteToken(Now);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);
        File.SetUnixFileMode(Path.GetDirectoryName(path)!, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.OtherExecute);

        // Act
        var findings = TokenFilePath.Inspect(path, home.Path, maxAge: null, Now);

        // Assert
        findings.Select(static finding => finding.Message).ShouldBe(["token directory: mode 0701 is wider than 0700", "token file: mode 0604 is wider than 0600"]);
        findings.ShouldAllSatisfy(static finding => finding.IsProblem.ShouldBeTrue());
    }

    [SymbolicLinkFact]
    public void A_link_on_the_way_to_the_file_is_the_only_finding()
    {
        // Arrange
        using var home = new TemporaryHome();
        home.WriteToken(Now);
        var link = Path.Combine(home.Path, "linked");
        Directory.CreateSymbolicLink(link, Path.Combine(home.Path, "store"));

        // Act
        var findings = TokenFilePath.Inspect(Path.Combine(link, "token"), home.Path, maxAge: null, Now);

        // Assert
        findings.ShouldHaveSingleItem().Message.ShouldContain($"'{link}' is a symbolic link", StringComparison.Ordinal);
    }
}
