namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// Tests the verify-references command against seeded Git repositories of source, configuration, and documentation
/// files.
/// </summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class VerifyReferencesCommandTests
{
    private const string Heading = "Reference validation failed:";
    private const string Bare = "bare issue/PR reference is not allowed; summarize durable context or link a maintained doc instead";

    [Fact]
    public async Task Verify_references_reports_each_reference_in_tracked_text_files_by_path_and_line()
    {
        // Arrange
        using var repository = await ReferenceTestRepository.Create(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["src/Rule.cs"] = "namespace Sample;\n\n// Remove once #123 ships.\ninternal static class Rule\n{\n"
                    + "    public const string Description = \"Members must be documented (see issue 45).\";\n}\n",
                [".github/workflows/ci.yml"] = "jobs:\n  build:\n    # Pinned until owner/runner#6 is released.\n    runs-on: ubuntu-latest\n",
                [".editorconfig"] = "root = true\n\n# Relaxed for PR #396.\n[*.cs]\nindent_size = 4\n",
                ["docs/guide.md"] = "# Guide\n\n```text\nRefs GH-77\n```\n",
                ["web/site.css"] = ":root {\n    border: 1px solid #333;\n    /* Remove after Epic #6. */\n}\n",
            },
            ReferenceTestRepository.Configuration(),
            TestContext.Current.CancellationToken);

        // Act
        var result = await ReferenceTestRepository.Verify(repository, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardOutput.ShouldBe(string.Empty);
        result.StandardError.ShouldBe(string.Join('\n',
            Heading,
            $"- .editorconfig:3: {Bare}",
            $"- .github/workflows/ci.yml:3: {Bare}",
            $"- docs/guide.md:4: {Bare}",
            $"- src/Rule.cs:3: {Bare}",
            $"- src/Rule.cs:6: {Bare}",
            $"- web/site.css:3: {Bare}",
            string.Empty));
    }

    [Fact]
    public async Task Verify_references_skips_binary_untracked_and_excluded_files_and_counts_the_rest()
    {
        // Arrange
        using var repository = await ReferenceTestRepository.Create(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [".gitattributes"] = "*.png binary\n*.dat -text\n",
                ["src/Program.cs"] = "#if DEBUG\n#region Setup\nvar color = \"#111827\";\n#endregion\n#endif\n",
                ["scripts/build.sh"] = "#!/usr/bin/env bash\n# Build every project.\ndotnet build\n",
                ["image.png"] = "#1",
                ["data.dat"] = "#2",
                ["roadmap/items/one.json"] = """{"outcome": "GitHub issue #342 is represented."}""",
                ["src/Web/wwwroot/lib/vendor.js"] = "// https://github.com/vendor/lib/issues/9\n",
            },
            ReferenceTestRepository.Configuration(exclude: """
                [
                  {"path": "roadmap/items/*.json", "reason": "Roadmap items map to GitHub issues for the sync."},
                  {"path": "src/*/wwwroot/lib/*", "reason": "Vendored third-party files keep their upstream text."}
                ]
                """),
            TestContext.Current.CancellationToken);
        repository.WriteBytes("detected.bin", [0x23, 0x31, 0x00]);
        await repository.Stage("detected.bin", TestContext.Current.CancellationToken);
        repository.WriteText("untracked.txt", "#3\n");

        // Act
        var result = await ReferenceTestRepository.Verify(repository, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardError.ShouldBe(string.Empty);
        result.StandardOutput.ShouldBe("Reference validation passed for 4 tracked text files.\n");
    }

    [Fact]
    public async Task Verify_references_reports_an_exclusion_that_matches_no_tracked_text_file()
    {
        // Arrange
        using var repository = await ReferenceTestRepository.Create(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["README.md"] = "# Readme\n" },
            ReferenceTestRepository.Configuration(exclude: """[{"path": "docs/retired.md", "reason": "Documents the old tracker."}]"""),
            TestContext.Current.CancellationToken);

        // Act
        var result = await ReferenceTestRepository.Verify(repository, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldBe(
            Heading + "\n- .config/sharedkernel-repo.json: $.references.exclude[0] (docs/retired.md) matches no tracked text file.\n");
    }

    [Fact]
    public async Task Verify_references_reads_the_working_tree_and_skips_files_deleted_from_it()
    {
        // Arrange
        using var repository = await ReferenceTestRepository.Create(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["docs/changed.md"] = "Clean.\n",
                ["docs/deleted.md"] = "Clean.\n",
                ["docs/invalid.md"] = "Clean.\n",
                ["docs/other.txt"] = "See #8.\n",
            },
            ReferenceTestRepository.Configuration(include: """["docs/*.md"]"""),
            TestContext.Current.CancellationToken);
        repository.WriteText("docs/changed.md", "Clean.\nTracked in #7.\n");
        repository.Delete("docs/deleted.md");
        repository.WriteBytes("docs/invalid.md", [0x23, 0x20, 0xFF, 0x0A]);

        // Act
        var result = await ReferenceTestRepository.Verify(repository, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldBe(string.Join('\n',
            Heading,
            $"- docs/changed.md:2: {Bare}",
            "- docs/invalid.md: is not valid UTF-8.",
            string.Empty));
    }

    [Fact]
    public async Task Verify_references_reports_a_text_file_larger_than_the_size_limit()
    {
        // Arrange
        using var repository = await ReferenceTestRepository.Create(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["docs/large.txt"] = "Clean.\n" },
            ReferenceTestRepository.Configuration(),
            TestContext.Current.CancellationToken);
        var line = new byte[1024 * 1024];
        Array.Fill(line, (byte)'a');
        line[^1] = (byte)'\n';
        await using (var stream = File.Open(Path.Combine(repository.RootPath, "docs", "large.txt"), FileMode.Create))
        {
            for (var index = 0; index < 64; index++)
            {
                await stream.WriteAsync(line, TestContext.Current.CancellationToken);
            }

            await stream.WriteAsync("a\n"u8.ToArray(), TestContext.Current.CancellationToken);
        }

        // Act
        var result = await ReferenceTestRepository.Verify(repository, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldBe(string.Join('\n', Heading, "- docs/large.txt: exceeds the 64 MiB size limit.", string.Empty));
    }

    [Theory]
    [InlineData("""{"version":1}""", ".config/sharedkernel-repo.json has no references section.")]
    [InlineData("""{"version":1,"references":{"include":["*"]}}""", ".config/sharedkernel-repo.json is not valid at $.references (line 1).")]
    [InlineData("""{"version":1,"references":{"include":[],"exclude":[]}}""", ".config/sharedkernel-repo.json: $.references.include must name at least one pattern.")]
    [InlineData("""{"version":1,"references":{"include":["../*"],"exclude":[]}}""", ".config/sharedkernel-repo.json: $.references.include[0] must be a repository-relative path pattern with '/' separators and without empty, '.', or '..' segments.")]
    [InlineData("""{"version":1,"references":{"include":["*"],"exclude":[{"path":"a\\b","reason":"r"}]}}""", ".config/sharedkernel-repo.json: $.references.exclude[0].path must be a repository-relative path pattern with '/' separators and without empty, '.', or '..' segments.")]
    [InlineData("""{"version":1,"references":{"include":["*"],"exclude":[{"path":"a","reason":" "}]}}""", ".config/sharedkernel-repo.json: $.references.exclude[0].reason must explain the exclusion in one line.")]
    [InlineData("""{"version":1,"references":{"include":["*"],"exclude":[{"path":"a","reason":"x\ny"}]}}""", ".config/sharedkernel-repo.json: $.references.exclude[0].reason must explain the exclusion in one line.")]
    [InlineData("""{"version":1,"references":{"include":["*"],"exclude":[{"path":"a","reason":"r"},{"path":"a","reason":"s"}]}}""", ".config/sharedkernel-repo.json: $.references.exclude[1].path repeats a pattern.")]
    [InlineData("""{"version":1,"references":{"include":["*"],"exclude":[{"path":"a"}]}}""", ".config/sharedkernel-repo.json is not valid at $.references.exclude[0] (line 1).")]
    public async Task Verify_references_names_the_file_and_JSON_path_of_an_invalid_references_section(string configuration, string expectedError)
    {
        // Arrange
        using var repository = await ReferenceTestRepository.Create(
            new Dictionary<string, string>(StringComparer.Ordinal),
            configuration,
            TestContext.Current.CancellationToken);

        // Act
        var result = await ReferenceTestRepository.Verify(repository, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardOutput.ShouldBe(string.Empty);
        result.StandardError.ShouldStartWith("repo: " + expectedError, StringComparison.Ordinal);
    }
}
