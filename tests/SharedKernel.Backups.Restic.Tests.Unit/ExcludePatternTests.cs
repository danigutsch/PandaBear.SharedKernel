namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests the supported subset of the exclude patterns that https://restic.readthedocs.io/en/stable/040_backup.html documents.</summary>
[Trait(TestTraitNames.CapabilityName, "BackupCatalog")]
public sealed class ExcludePatternTests
{
    [Theory]
    [InlineData("linux", "foo", "/dir1/foo/dir2/file", true)]
    [InlineData("linux", "foo", "/dir/foo", true)]
    [InlineData("linux", "foo", "/dir/foobar", false)]
    [InlineData("linux", "foo", "/dir/barfoo", false)]
    [InlineData("linux", "foo/", "/dir/foo/file", true)]
    [InlineData("linux", "Foo", "/dir/foo", false)]
    [InlineData("linux", "foo/bar", "/dir/foo/bar/file", true)]
    [InlineData("linux", "foo/bar", "/dir/foo/x/bar", false)]
    [InlineData("linux", "/bin", "/bin/bash", true)]
    [InlineData("linux", "/bin", "/usr/bin/restic", false)]
    [InlineData("linux", "*.go", "/dir/main.go", true)]
    [InlineData("linux", "*.go", "/dir/main.go/x", true)]
    [InlineData("linux", "*.go", "/dir/main.goo", false)]
    [InlineData("linux", "*", "/a", true)]
    [InlineData("linux", "a*b*c", "/aXbXbXc", true)]
    [InlineData("linux", "a*b*c", "/aXbXbX", false)]
    [InlineData("linux", "/dir/*/file", "/dir/a/file", true)]
    [InlineData("linux", "/dir/*/file", "/dir/a/b/file", false)]
    [InlineData("linux", "file?", "/dir/file1", true)]
    [InlineData("linux", "file?", "/dir/file", false)]
    [InlineData("linux", "file?", "/dir/file\U0001F600", true)]
    [InlineData("linux", "foo/**/bar", "/foo/dir1/dir2/bar/file", true)]
    [InlineData("linux", "foo/**/bar", "/dir/foo/bar", true)]
    [InlineData("linux", "foo/**/bar", "/foo/dir1/baz", false)]
    [InlineData("linux", "/foo/**/bar", "/dir/foo/a/bar", false)]
    [InlineData("linux", "**/foo_bar", "/a/b/foo_bar", true)]
    [InlineData("linux", "$HOME/.cache", "/home/example/.cache/x", true)]
    [InlineData("linux", "$HOME/.cache", "/home/other/.cache/x", false)]
    [InlineData("linux", "$HOME/.cache", "/srv/home/example/.cache", false)]
    [InlineData("windows", "appdata/local", @"C:\Users\example\AppData\Local\x", true)]
    [InlineData("windows", @"appdata\local", @"C:\Users\example\AppData\Local\x", true)]
    [InlineData("windows", @"c:\users\*\file", @"C:\Users\example\FILE", true)]
    [InlineData("windows", "D:/Users", @"C:\Users", false)]
    [InlineData("windows", "$Recycle.Bin", @"C:\$RECYCLE.BIN\x", true)]
    [InlineData("windows", "#recycle", @"C:\#recycle", true)]
    public void A_pattern_matches_whole_segments_as_restic_documents(string platform, string pattern, string path, bool expected)
    {
        // Arrange
        ExcludePattern exclude = new(pattern, platform, CatalogScenario.Home);
        var segments = BackupPlatform.Segments(platform, path, CatalogScenario.Home);

        // Act
        var isMatch = exclude.Matches(segments);

        // Assert
        ExcludePattern.Problem(pattern, platform).ShouldBeNull();
        isMatch.ShouldBe(expected);
    }

    [Theory]
    [InlineData("/dir/*", "/dir", true)]
    [InlineData("/dir/**", "/dir", true)]
    [InlineData("/dir/*/*", "/dir", false)]
    [InlineData("/dir/*.txt", "/dir", false)]
    [InlineData("/dir/file", "/dir", false)]
    public void A_directory_is_hidden_when_the_pattern_matches_everything_in_it(string pattern, string path, bool expected)
    {
        // Arrange
        ExcludePattern exclude = new(pattern, BackupPlatform.Linux, CatalogScenario.Home);

        // Act
        var isHidden = exclude.Hides(BackupPlatform.Segments(BackupPlatform.Linux, path, CatalogScenario.Home));

        // Assert
        isHidden.ShouldBe(expected);
    }

    [Theory]
    [InlineData("linux", null, "one line")]
    [InlineData("linux", "", "one line")]
    [InlineData("linux", " a", "white space")]
    [InlineData("linux", "a\tb", "one line")]
    [InlineData("linux", "!a", "start with !")]
    [InlineData("linux", "[ab]", "have [")]
    [InlineData("linux", "~/a", "start with ~")]
    [InlineData("windows", @"~\a", "start with ~")]
    [InlineData("linux", @"a\*", @"have \")]
    [InlineData("linux", "$CACHE/a", "except in $HOME/")]
    [InlineData("linux", "$HOMER/a", "except in $HOME/")]
    [InlineData("linux", "$HOME", "except in $HOME/")]
    [InlineData("linux", "$HOME/", "except in $HOME/")]
    [InlineData("linux", "$HOME/$USER", "except in $HOME/")]
    [InlineData("linux", "a/$$b", "except in $HOME/")]
    [InlineData("windows", "%TEMP%/a", "variable")]
    [InlineData("windows", "/Users", "start with a separator")]
    [InlineData("windows", @"\Users", "start with a separator")]
    [InlineData("windows", "a/C:/b", "letter of a drive")]
    [InlineData("windows", "C:a", "letter of a drive")]
    [InlineData("linux", "a//b", "empty segment")]
    [InlineData("linux", "a/../b", "empty segment")]
    [InlineData("linux", "./a", "empty segment")]
    [InlineData("linux", "/", "empty segment")]
    [InlineData("linux", "a**/b", "whole segment")]
    [InlineData("linux", "/**", "more than **")]
    public void A_pattern_outside_the_subset_is_refused(string platform, string? pattern, string expected)
    {
        // Act
        var problem = ExcludePattern.Problem(pattern, platform);

        // Assert
        problem.ShouldNotBeNull().ShouldContain(expected, StringComparison.Ordinal);
    }
}
