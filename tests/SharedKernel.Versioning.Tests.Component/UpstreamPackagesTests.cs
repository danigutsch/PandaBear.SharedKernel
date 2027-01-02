using System.Xml.Linq;
using SharedKernel.Processes;

namespace SharedKernel.Versioning.Tests.Component;

/// <summary>Tests how a candidate depends on SharedKernel packages that another repository releases.</summary>
public static class UpstreamPackagesTests
{
    private const string Core = "PandaBear.SharedKernel.Results";
    private const string Own = "PandaBear.SharedKernel.AI";

    [Fact]
    public static void A_dependency_may_have_the_version_that_a_pin_names()
    {
        // Arrange
        using var temporary = new TemporaryReleasePrepDirectory();
        UpstreamRepository.Write(temporary.Root, Core, "1.0.0-alpha.1");
        var package = NuGetPackageBuilder.WritePackage(temporary.PackageDirectory, Own, "2.0.0", (Core, "1.0.0-alpha.1"));

        // Act
        var upstream = UpstreamPackages.Read(temporary.Root);
        var ids = LocalFeed.ReadPackageIds([package], "2.0.0", upstream);

        // Assert
        ids.ShouldBe([Own]);
        upstream.PackageIds.ShouldBe([Core]);
    }

    [Theory]
    [InlineData(Core, "1.0.0-alpha.2")]
    [InlineData("PandaBear.SharedKernel.Mediator", "1.0.0-alpha.1")]
    public static void A_dependency_that_no_pin_names_exactly_is_refused(string dependency, string version)
    {
        // Arrange
        using var temporary = new TemporaryReleasePrepDirectory();
        UpstreamRepository.Write(temporary.Root, Core, "1.0.0-alpha.1");
        var package = NuGetPackageBuilder.WritePackage(temporary.PackageDirectory, Own, "2.0.0", (dependency, version));
        var upstream = UpstreamPackages.Read(temporary.Root);

        // Act
        Action action = () => LocalFeed.ReadPackageIds([package], "2.0.0", upstream);

        // Assert
        action.ShouldThrow<ArgumentException>().Message.ShouldContain($"expected {dependency} dependency version 2.0.0", StringComparison.Ordinal);
    }

    [Fact]
    public static void A_dependency_on_a_package_of_the_candidate_has_its_version_although_a_pin_names_another()
    {
        // Arrange
        using var temporary = new TemporaryReleasePrepDirectory();
        UpstreamRepository.Write(temporary.Root, Core, "1.0.0-alpha.1");
        var core = NuGetPackageBuilder.WritePackage(temporary.PackageDirectory, Core, "2.0.0");
        var dependent = NuGetPackageBuilder.WritePackage(temporary.PackageDirectory, Own, "2.0.0", (Core, "1.0.0-alpha.1"));
        var upstream = UpstreamPackages.Read(temporary.Root);

        // Act
        Action action = () => LocalFeed.ReadPackageIds([dependent, core], "2.0.0", upstream);

        // Assert
        action.ShouldThrow<ArgumentException>().Message.ShouldContain($"expected {Core} dependency version 2.0.0", StringComparison.Ordinal);
    }

    [Fact]
    public static async Task A_package_of_the_candidate_never_comes_from_the_upstream_feed()
    {
        // Arrange
        using var temporary = new TemporaryReleasePrepDirectory();
        UpstreamRepository.Write(temporary.Root, Core, "1.0.0-alpha.1");
        Directory.CreateDirectory(temporary.OutputDirectory);
        var feed = new CandidateFeed(temporary.PackageDirectory, "2.0.0", new Uri("https://example.test/v3/index.json"), UpstreamPackages.Read(temporary.Root));

        // Act
        await feed.WriteNuGetConfig(temporary.OutputDirectory, [Core]);
        var config = XDocument.Load(Path.Combine(temporary.OutputDirectory, "NuGet.config"));

        // Assert
        config.Descendants("package").Where(static package => (string?)package.Attribute("pattern") == Core).ShouldHaveSingleItem()
            .Parent.ShouldNotBeNull().Attribute("key").ShouldNotBeNull().Value.ShouldBe("sharedkernel-local");
    }

    [Fact]
    public static async Task Each_upstream_package_comes_only_from_the_upstream_feed()
    {
        // Arrange
        using var temporary = new TemporaryReleasePrepDirectory();
        var upstreamFeed = UpstreamRepository.Write(temporary.Root, Core, "1.0.0-alpha.1");
        Directory.CreateDirectory(temporary.OutputDirectory);
        NuGetPackageBuilder.WritePackage(upstreamFeed, Core + ".Unlisted", "1.0.0-alpha.1");
        var feed = new CandidateFeed(temporary.PackageDirectory, "2.0.0", new Uri("https://example.test/v3/index.json"), UpstreamPackages.Read(temporary.Root));

        // Act
        await feed.WriteNuGetConfig(temporary.OutputDirectory, [Own]);
        var config = XDocument.Load(Path.Combine(temporary.OutputDirectory, "NuGet.config"));

        // Assert
        var mapping = config.Descendants("packageSource").Where(static source => (string?)source.Attribute("key") == "sharedkernel-upstream").ShouldHaveSingleItem();
        mapping.Elements("package").Select(static package => (string?)package.Attribute("pattern")).ShouldBe([Core]);
        var source = config.Descendants("add").First(static add => (string?)add.Attribute("key") == "sharedkernel-upstream");
        var copies = source.Attribute("value").ShouldNotBeNull().Value;
        copies.ShouldBe(Path.Combine(temporary.OutputDirectory, "upstream"));
        Directory.GetFiles(copies).Select(Path.GetFileName).ShouldBe([Core + ".1.0.0-alpha.1.nupkg"], "Only packages that a pin names can be restored.");
    }

    [Fact]
    public static async Task A_package_that_changes_after_the_pins_are_read_is_refused()
    {
        // Arrange
        using var temporary = new TemporaryReleasePrepDirectory();
        var upstreamFeed = UpstreamRepository.Write(temporary.Root, Core, "1.0.0-alpha.1");
        var feed = new CandidateFeed(temporary.PackageDirectory, "2.0.0", new Uri("https://example.test/v3/index.json"), UpstreamPackages.Read(temporary.Root));
        await File.WriteAllTextAsync(Path.Combine(upstreamFeed, Core + ".1.0.0-alpha.1.nupkg"), "changed", TestContext.Current.CancellationToken);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<ArgumentException>(async () => await feed.WriteNuGetConfig(temporary.OutputDirectory, [Own]));

        // Assert
        exception.Message.ShouldContain("Candidate package changed", StringComparison.Ordinal);
    }

    [Fact]
    public static async Task A_configuration_that_is_written_again_holds_only_the_named_packages()
    {
        // Arrange
        using var temporary = new TemporaryReleasePrepDirectory();
        UpstreamRepository.Write(temporary.Root, Core, "1.0.0-alpha.1");
        var feed = new CandidateFeed(temporary.PackageDirectory, "2.0.0", new Uri("https://example.test/v3/index.json"), UpstreamPackages.Read(temporary.Root));
        var copies = Path.Combine(temporary.OutputDirectory, "upstream");
        NuGetPackageBuilder.WritePackage(copies, "PandaBear.SharedKernel.Stale", "1.0.0");

        // Act
        await feed.WriteNuGetConfig(temporary.OutputDirectory, [Own]);

        // Assert
        Directory.GetFiles(copies).Select(Path.GetFileName).ShouldBe([Core + ".1.0.0-alpha.1.nupkg"]);
    }

    [Fact]
    public static async Task A_baseline_needs_a_local_feed_before_anything_is_packed()
    {
        // Arrange
        using var temporary = new TemporaryReleasePrepDirectory();
        var feed = UpstreamRepository.Write(temporary.Root, Core, "1.0.0-alpha.1");
        Directory.Delete(feed, recursive: true);
        var runner = ScriptedProcessRunner.Answering(static _ => new ProcessOutput(0, string.Empty));
        var validator = new CandidateValidator(runner, new ExecutableMap(static command => "/usr/bin/" + command), TimeProvider.System);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<ArgumentException>(async () => await validator.Create(
            new CandidateOptions(temporary.Root, "2.0.0", BaselineVersion: "1.0.0"), TextWriter.Null, TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldContain("to an existing local feed", StringComparison.Ordinal);
        runner.Runs.Where(static run => run.Arguments[0] == "pack").ShouldBeEmpty();
    }

    [Fact]
    public static void A_repository_without_a_pin_needs_no_feed()
    {
        // Arrange
        using var temporary = new TemporaryReleasePrepDirectory();

        // Act
        var upstream = UpstreamPackages.Read(temporary.Root);

        // Assert
        upstream.Feed.ShouldBeNull();
        upstream.PackageIds.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("not json", "is not a valid candidate manifest")]
    [InlineData("{ \"packageVersion\": 1 }", "is not a valid candidate manifest")]
    [InlineData("[]", "names no package version or no packages")]
    [InlineData("{ }", "names no package version or no packages")]
    [InlineData("{ \"packageVersion\": \"1.0.0-alpha.1\" }", "names no package version or no packages")]
    [InlineData("{ \"packageVersion\": \"1.0.0-alpha.1\", \"packageSha256\": { \"Other.1.0.0-alpha.1.nupkg\": \"00\" } }", "is not a SharedKernel package of version")]
    [InlineData("{ \"packageVersion\": \"1.0.0-alpha.1\", \"packageSha256\": { \"PandaBear.SharedKernel.Results.1.0.0-alpha.1.nupkg\": \"00\" } }", "Candidate package changed")]
    [InlineData("{ \"packageVersion\": \"1.0.0-alpha.1\", \"packageSha256\": { \"PandaBear.SharedKernel.IO.1.0.0-alpha.1.nupkg\": \"00\" } }", "Candidate package is missing")]
    public static void An_invalid_pin_or_a_changed_package_is_refused(string pin, string expected)
    {
        // Arrange
        using var temporary = new TemporaryReleasePrepDirectory();
        UpstreamRepository.Write(temporary.Root, Core, "1.0.0-alpha.1");
        File.WriteAllText(UpstreamRepository.PinPath(temporary.Root), pin);

        // Act
        Action action = () => UpstreamPackages.Read(temporary.Root);

        // Assert
        action.ShouldThrow<ArgumentException>().Message.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Fact]
    public static void Two_pins_cannot_name_the_same_package()
    {
        // Arrange
        using var temporary = new TemporaryReleasePrepDirectory();
        UpstreamRepository.Write(temporary.Root, Core, "1.0.0-alpha.1");
        File.Copy(UpstreamRepository.PinPath(temporary.Root), Path.Combine(temporary.Root, ".config", "second-candidate.json"));

        // Act
        Action action = () => UpstreamPackages.Read(temporary.Root);

        // Assert
        action.ShouldThrow<ArgumentException>().Message.ShouldContain("Two pins name the package " + Core, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("PandaBear.SharedKernel.*", "PandaBear.Other.*", "exclusively to one local feed")]
    [InlineData("pattern=\"*\"", "pattern=\"PandaBear.SharedKernel.IO\"", "exclusively to one local feed")]
    [InlineData("value=\"feed\"", "value=\"missing\"", "to an existing local feed")]
    [InlineData("value=\"feed\"", "value=\"\"", "to an existing local feed")]
    [InlineData("add key=\"local\"", "add key=\"other\"", "to an existing local feed")]
    public static void The_upstream_feed_is_one_local_directory(string valid, string changed, string expected)
    {
        // Arrange
        using var temporary = new TemporaryReleasePrepDirectory();
        UpstreamRepository.Write(temporary.Root, Core, "1.0.0-alpha.1");
        var configuration = Path.Combine(temporary.Root, "NuGet.Config");
        File.WriteAllText(configuration, File.ReadAllText(configuration).Replace(valid, changed, StringComparison.Ordinal));

        // Act
        Action action = () => UpstreamPackages.Read(temporary.Root);

        // Assert
        action.ShouldThrow<ArgumentException>().Message.ShouldContain(expected, StringComparison.Ordinal);
    }
}
