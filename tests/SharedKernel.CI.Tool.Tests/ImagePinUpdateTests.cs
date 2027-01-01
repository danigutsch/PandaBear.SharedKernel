namespace SharedKernel.CI.Tool.Tests;

/// <summary>Guards <c>ci update-image-pin</c>, which rewrites the tag and digest of a job image in workflow files.</summary>
[TestScope(TestScope.Component)]
public sealed class ImagePinUpdateTests
{
    [Fact]
    public async Task Without_force_the_changes_are_listed_and_no_file_is_written()
    {
        // Arrange
        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.Update();

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldBe(
            $"{ImagePinScenario.Ci}:6: {ImagePinScenario.OldReference}\n"
            + $"{ImagePinScenario.Check}:6: {ImagePinScenario.OldReference}\n"
            + $"{ImagePinScenario.Check}:14: {ImagePinScenario.OldReference}\n"
            + $"{ImagePinScenario.Check}:20: {ImagePinScenario.OldReference}\n"
            + $"Preview: 4 references in 2 files would name {ImagePinScenario.NewReference}. Pass --force to write them.\n");
        scenario.Read(ImagePinScenario.Check).ShouldBe(ImagePinScenario.CheckWorkflow(ImagePinScenario.OldReference));
        scenario.Read(ImagePinScenario.Ci).ShouldBe(ImagePinScenario.CiWorkflow(ImagePinScenario.OldReference));
    }

    [Fact]
    public async Task With_force_tag_and_digest_change_together_and_nothing_else_does()
    {
        // Arrange
        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.Update("--force");

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldEndWith($"Wrote 4 references in 2 files: they name {ImagePinScenario.NewReference}.\n", StringComparison.Ordinal);
        scenario.Read(ImagePinScenario.Check).ShouldBe(ImagePinScenario.CheckWorkflow(ImagePinScenario.NewReference), "Comments, the other images and the layout stay.");
        scenario.Read(ImagePinScenario.Ci).ShouldBe(ImagePinScenario.CiWorkflow(ImagePinScenario.NewReference), "Windows line endings stay.");
    }

    [Fact]
    public async Task A_second_run_with_the_same_arguments_changes_nothing()
    {
        // Arrange
        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);
        var written = await scenario.Update("--force");
        written.ShouldSucceed();

        // Act
        var result = await scenario.Update("--force");

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldBe($"Nothing to change: 4 references already name {ImagePinScenario.NewReference}.\n");
        scenario.Read(ImagePinScenario.Check).ShouldBe(ImagePinScenario.CheckWorkflow(ImagePinScenario.NewReference));
    }

    [Fact]
    public async Task The_written_files_pass_the_workflow_pin_check()
    {
        // Arrange
        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);
        var written = await scenario.Update("--force");
        written.ShouldSucceed();

        // Act
        var result = await scenario.Run("verify-workflows", "--no-lint");

        // Assert
        result.ShouldSucceed();
    }

    [Fact]
    public async Task A_byte_order_mark_stays_where_it_was()
    {
        // Arrange
        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);
        scenario.Write(ImagePinScenario.Ci, "\uFEFF" + ImagePinScenario.CiWorkflow(ImagePinScenario.OldReference));
        await GitCheckout.CommitAll(scenario.Root, TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.Update("--force");

        // Assert
        result.ShouldSucceed();
        var bytes = await File.ReadAllBytesAsync(Path.Combine(scenario.Root, ImagePinScenario.Ci), TestContext.Current.CancellationToken);
        bytes.ShouldBe([0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes(ImagePinScenario.CiWorkflow(ImagePinScenario.NewReference))]);
    }

    [Theory]
    [InlineData("--digest", "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210")]
    [InlineData("--digest", "sha256:fedcba9876543210fedcba9876543210fedcba9876543210fedcba987654321")]
    [InlineData("--digest", "sha256:fedcba9876543210fedcba9876543210fedcba9876543210fedcba98765432100")]
    [InlineData("--digest", "sha256:FEDCBA9876543210fedcba9876543210fedcba9876543210fedcba9876543210")]
    [InlineData("--digest", "sha512:fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210")]
    [InlineData("--tag", "2.0.0@sha256:fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210")]
    [InlineData("--tag", "-latest")]
    [InlineData("--tag", "a b")]
    [InlineData("--image", "registry.example.test/team/ci:2.0.0")]
    [InlineData("--image", "team/ci")]
    [InlineData("--image", "ci")]
    [InlineData("--image", "registry.example.test/Team/ci")]
    public async Task An_image_tag_or_digest_that_is_not_one_is_refused_before_any_file_is_read(string option, string value)
    {
        // Arrange
        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);
        string[] arguments = ["update-image-pin", "--image", ImagePinScenario.Image, "--tag", ImagePinScenario.NewTag, "--digest", ImagePinScenario.NewDigest, "--force"];
        arguments[Array.IndexOf(arguments, option) + 1] = value;

        // Act
        var result = await scenario.Run(arguments);

        // Assert
        result.ShouldFail(1, option + " requires ");
        scenario.Read(ImagePinScenario.Check).ShouldBe(ImagePinScenario.CheckWorkflow(ImagePinScenario.OldReference));
    }

    [Fact]
    public async Task An_image_that_no_workflow_file_names_is_refused()
    {
        // Arrange
        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.Run("update-image-pin", "--image", "registry.example.test/team/other", "--tag", ImagePinScenario.NewTag, "--digest", ImagePinScenario.NewDigest, "--force");

        // Assert
        result.ShouldFail(2, "No workflow file names registry.example.test/team/other with a tag and a SHA-256 digest.");
    }

    [Theory]
    [InlineData("--force")]
    [InlineData("--root")]
    public async Task A_file_with_uncommitted_changes_is_refused_and_no_file_is_written(string mode)
    {
        // Arrange
        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);
        var edited = ImagePinScenario.CiWorkflow(ImagePinScenario.OldReference) + "# edited\r\n";
        scenario.Write(ImagePinScenario.Ci, edited);

        // Act
        var result = await scenario.Update(mode == "--force" ? ["--force"] : ["--root", "."]);

        // Assert
        result.ShouldFail(2, $"{ImagePinScenario.Ci} has changes that are not committed. Commit or discard them first.");
        scenario.Read(ImagePinScenario.Ci).ShouldBe(edited);
        scenario.Read(ImagePinScenario.Check).ShouldBe(ImagePinScenario.CheckWorkflow(ImagePinScenario.OldReference));
    }

    [Fact]
    public async Task A_new_workflow_file_that_names_the_image_is_refused_until_it_is_committed()
    {
        // Arrange
        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);
        scenario.Write(".forgejo/workflows/new.yml", ImagePinScenario.CiWorkflow(ImagePinScenario.OldReference));

        // Act
        var result = await scenario.Update("--force");

        // Assert
        result.ShouldFail(2, ".forgejo/workflows/new.yml has changes that are not committed. Commit or discard them first.");
    }

    [Fact]
    public async Task An_uncommitted_change_in_a_file_that_does_not_name_the_image_is_left_alone()
    {
        // Arrange
        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);
        scenario.Write(".forgejo/workflows/other.yml", "on: push\njobs: {}\n");
        scenario.Write("README.md", "text\n");

        // Act
        var result = await scenario.Update("--force");

        // Assert
        result.ShouldSucceed();
        scenario.Read(".forgejo/workflows/other.yml").ShouldBe("on: push\njobs: {}\n");
    }

    [Fact]
    public async Task A_directory_that_is_no_git_checkout_is_refused()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(directory.Path, ".forgejo/workflows"));
        await File.WriteAllTextAsync(Path.Combine(directory.Path, ImagePinScenario.Check), ImagePinScenario.CheckWorkflow(ImagePinScenario.OldReference), TestContext.Current.CancellationToken);

        // Act
        var result = await RepositoryToolInvocation.Run(
            directory.Path,
            ["update-image-pin", "--image", ImagePinScenario.Image, "--tag", ImagePinScenario.NewTag, "--digest", ImagePinScenario.NewDigest, "--force"],
            GitCheckout.RealGit(new ProcessLog()),
            TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2);
        var content = await File.ReadAllTextAsync(Path.Combine(directory.Path, ImagePinScenario.Check), TestContext.Current.CancellationToken);
        content.ShouldBe(ImagePinScenario.CheckWorkflow(ImagePinScenario.OldReference));
    }

    [Theory]
    [InlineData("\"registry.example.test/team/c\\x69:1.2.3@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\"")]
    [InlineData("\"registry.example.test/team/\\\n        ci:1.2.3@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\"")]
    public async Task A_reference_that_text_replacement_cannot_reach_is_refused_and_no_file_is_written(string image)
    {
        // Arrange
        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);
        scenario.Write(".forgejo/workflows/escaped.yml", $"jobs:\n  a:\n    container:\n      image: {image}\n");
        await GitCheckout.CommitAll(scenario.Root, TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.Update("--force");

        // Assert
        result.ShouldFail(2, $".forgejo/workflows/escaped.yml:4: A reference of {ImagePinScenario.Image} is written with an escape or over several lines, so it cannot be replaced. Write it on one line without escapes.");
        scenario.Read(ImagePinScenario.Check).ShouldBe(ImagePinScenario.CheckWorkflow(ImagePinScenario.OldReference));
    }

    [Fact]
    public async Task A_reference_inside_a_command_line_changes_too()
    {
        // Arrange
        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);
        var workflow = $"jobs:\n  a:\n    steps:\n      - run: tool --image={ImagePinScenario.OldReference} ({ImagePinScenario.OldReference})\n";
        scenario.Write(".forgejo/workflows/run.yml", workflow);
        await GitCheckout.CommitAll(scenario.Root, TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.Update("--force");

        // Assert
        result.ShouldSucceed();
        scenario.Read(".forgejo/workflows/run.yml").ShouldBe(workflow.Replace(ImagePinScenario.OldReference, ImagePinScenario.NewReference, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_workflows_directory_that_the_pin_check_is_given_is_updated_too()
    {
        // Arrange
        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);
        scenario.Write("ci/workflows/extra.yml", ImagePinScenario.CiWorkflow(ImagePinScenario.OldReference));
        await GitCheckout.CommitAll(scenario.Root, TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.Update("--force", "--workflows", "ci/workflows");

        // Assert
        result.ShouldSucceed();
        scenario.Read("ci/workflows/extra.yml").ShouldBe(ImagePinScenario.CiWorkflow(ImagePinScenario.NewReference));
    }

    [Fact]
    public async Task A_change_that_git_status_is_told_to_overlook_is_still_refused()
    {
        // Arrange
        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);
        await RealProcess.Run("git", ["update-index", "--skip-worktree", ImagePinScenario.Ci], scenario.Root, TestContext.Current.CancellationToken);
        var edited = ImagePinScenario.CiWorkflow(ImagePinScenario.OldReference) + "# edited\r\n";
        scenario.Write(ImagePinScenario.Ci, edited);

        // Act
        var result = await scenario.Update("--force");

        // Assert
        result.ShouldFail(2, $"{ImagePinScenario.Ci} has changes that are not committed. Commit or discard them first.");
        scenario.Read(ImagePinScenario.Ci).ShouldBe(edited);
    }

    [Fact]
    public async Task Nested_aliases_do_not_multiply_the_work()
    {
        // Arrange
        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);
        var levels = string.Concat(Enumerable.Range(1, 30).Select(static level => $"  l{level}: &l{level} [*l{level - 1}, *l{level - 1}, *l{level - 1}, *l{level - 1}]\n"));
        scenario.Write(".forgejo/workflows/aliases.yml", $"x:\n  l0: &l0 {ImagePinScenario.OldReference}\n{levels}jobs: {{}}\n");
        await GitCheckout.CommitAll(scenario.Root, TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.Update("--force");

        // Assert
        result.ShouldSucceed();
        scenario.Read(".forgejo/workflows/aliases.yml").ShouldContain(ImagePinScenario.NewReference, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_workflow_file_that_is_a_link_is_refused_and_no_file_is_written()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            // WHY: Creating a symbolic link needs a privilege on Windows.
            return;
        }

        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);
        File.CreateSymbolicLink(Path.Combine(scenario.Root, ".forgejo/workflows/linked.yml"), Path.Combine(scenario.Root, ImagePinScenario.Check));

        // Act
        var result = await scenario.Update("--force");

        // Assert
        result.ShouldFail(2, ".forgejo/workflows/linked.yml is a link or larger than 1 MiB, so it cannot be updated.");
        scenario.Read(ImagePinScenario.Check).ShouldBe(ImagePinScenario.CheckWorkflow(ImagePinScenario.OldReference));
    }

    [Fact]
    public async Task A_workflow_directory_that_is_a_link_is_refused_and_no_file_is_written()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            // WHY: Creating a symbolic link needs a privilege on Windows.
            return;
        }

        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);
        Directory.CreateSymbolicLink(Path.Combine(scenario.Root, ".forgejo/workflows/linked"), Path.Combine(scenario.Root, ".github/workflows"));

        // Act
        var result = await scenario.Update("--force");

        // Assert
        result.ShouldFail(2, ".forgejo/workflows/linked:1: The directory is a link, so it cannot be checked.");
        scenario.Read(ImagePinScenario.Check).ShouldBe(ImagePinScenario.CheckWorkflow(ImagePinScenario.OldReference));
    }

    [Fact]
    public async Task A_workflow_file_over_the_size_limit_is_refused_and_no_file_is_written()
    {
        // Arrange
        using var scenario = await ImagePinScenario.Create(TestContext.Current.CancellationToken);
        scenario.Write(".forgejo/workflows/large.yml", new string('#', (1024 * 1024) + 1));

        // Act
        var result = await scenario.Update("--force");

        // Assert
        result.ShouldFail(2, ".forgejo/workflows/large.yml is a link or larger than 1 MiB, so it cannot be updated.");
        scenario.Read(ImagePinScenario.Check).ShouldBe(ImagePinScenario.CheckWorkflow(ImagePinScenario.OldReference));
    }

    [Fact]
    public async Task A_workflow_file_in_another_encoding_is_refused_and_no_file_is_written()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scenario = await ImagePinScenario.Create(ct);
        await File.WriteAllBytesAsync(Path.Combine(scenario.Root, ".forgejo/workflows/other.yml"), [0x6A, 0x6F, 0x62, 0x73, 0x3A, 0xFF, 0x0A], ct);

        // Act
        var result = await scenario.Update("--force");

        // Assert
        result.ShouldFail(2, ".forgejo/workflows/other.yml is not UTF-8, so it cannot be updated.");
        scenario.Read(ImagePinScenario.Check).ShouldBe(ImagePinScenario.CheckWorkflow(ImagePinScenario.OldReference));
    }
}
