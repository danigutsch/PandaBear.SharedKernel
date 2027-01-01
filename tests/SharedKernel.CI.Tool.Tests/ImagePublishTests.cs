using System.Text;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Guards <c>ci publish-image</c>, which builds, rehearses and pushes a job image from a committed recipe.</summary>
[TestScope(TestScope.Component)]
public sealed class ImagePublishTests
{
    [Fact]
    public async Task The_image_is_built_rehearsed_pushed_and_read_back_and_its_reference_is_printed()
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.Publish();

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldBe($"{ImagePublishScenario.Image}@{ImagePublishScenario.Digest}\n");
        scenario.Steps.ShouldBe(["build", "rehearse", "push", "pull", "inspect"]);
        scenario.Arguments["build"][..^3].ShouldBe([
            "build", "--network=none", "--pull=never", "--layers=false", "--timestamp=0",
            "--label", "org.opencontainers.image.revision=" + scenario.Commit,
            "--label", "org.opencontainers.image.source=https://forge.example.test/team/repo"]);
        scenario.Arguments["build"][^3].ShouldBe("--iidfile");
        scenario.Arguments["rehearse"].ShouldBe(["--image", ImagePublishScenario.Id, "--"]);
        scenario.Arguments["push"][0..2].ShouldBe(["push", "--digestfile"]);
        scenario.Arguments["push"][3..].ShouldBe([ImagePublishScenario.Id, "docker://" + ImagePublishScenario.Image]);
        scenario.Arguments["pull"].ShouldBe(["pull", ImagePublishScenario.Name + "@" + ImagePublishScenario.Digest]);
        scenario.Arguments["inspect"].ShouldBe(["image", "inspect", "--format", "{{.Id}}", ImagePublishScenario.Name + "@" + ImagePublishScenario.Digest]);
    }

    [Fact]
    public async Task The_build_context_holds_the_recipe_of_the_commit_and_the_listed_inputs_and_is_removed_afterwards()
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);
        scenario.Write(ImagePublishScenario.Recipe + "/ignored.txt", "Git ignores this file, so the work tree counts as clean.\n");

        // Act
        var result = await scenario.Publish();

        // Assert
        result.ShouldSucceed();
        string[] files = [.. scenario.Context.Keys.Order(StringComparer.Ordinal)];
        files.ShouldBe(["Containerfile", "SHA256SUMS", "tools/input.bin"]);
        scenario.Context["tools/input.bin"].ShouldBe(ImagePublishScenario.InputContent);
        Directory.Exists(scenario.ContextDirectory).ShouldBeFalse();
    }

    [Theory]
    [InlineData("build")]
    [InlineData("rehearse", "build")]
    [InlineData("push", "build", "rehearse")]
    [InlineData("pull", "build", "rehearse", "push")]
    [InlineData("inspect", "build", "rehearse", "push", "pull")]
    public async Task A_step_that_fails_stops_every_step_after_it(string failing, params string[] before)
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);
        scenario.FailingStep = failing;

        // Act
        var result = await scenario.Publish();

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBeEmpty();
        scenario.Steps.ShouldBe([.. before, failing]);
        Directory.Exists(scenario.ContextDirectory).ShouldBeFalse();
    }

    [Fact]
    public async Task A_work_tree_with_changes_is_refused_before_the_build()
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);
        scenario.Write("other/new.txt", "not committed\n");

        // Act
        var result = await scenario.Publish();

        // Assert
        result.ShouldFail(2, "The work tree has changes that are not committed.");
        scenario.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_commit_that_is_not_checked_out_is_refused_before_the_build()
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);
        var first = scenario.Commit;
        scenario.Write("other/file.txt", "changed\n");
        await GitCheckout.CommitAll(scenario.Root, TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.Run("publish-image", "--commit", first, "--recipe", ImagePublishScenario.Recipe, "--inputs", scenario.Inputs, "--image", ImagePublishScenario.Image, "--", "rehearse", "{image}");

        // Assert
        result.ShouldFail(2, $"{first} is not the commit that is checked out. Name the full commit of HEAD.");
        scenario.Steps.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("{hash}  tools/missing.bin\n", "tools/missing.bin is not in the inputs directory.")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000  tools/input.bin\n", "tools/input.bin does not match its SHA-256 in SHA256SUMS.")]
    [InlineData("{hash}  ../input.bin\n", "SHA256SUMS has a line that is not <SHA-256>  <relative path>: ")]
    [InlineData("{hash}  /etc/passwd\n", "SHA256SUMS has a line that is not <SHA-256>  <relative path>: ")]
    [InlineData("{hash} tools/input.bin\n", "SHA256SUMS has a line that is not <SHA-256>  <relative path>: ")]
    [InlineData("{hash}  tools/input.bin\n{hash}  Containerfile\n", "Containerfile is listed in SHA256SUMS and is a file of the recipe or listed twice.")]
    [InlineData("{hash}  tools/input.bin\n{hash}  tools/input.bin\n", "tools/input.bin is listed in SHA256SUMS and is a file of the recipe or listed twice.")]
    public async Task An_input_that_the_list_does_not_prove_is_refused_before_the_build(string sums, string problem)
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken, sums);
        await File.WriteAllTextAsync(Path.Combine(scenario.Inputs, "Containerfile"), ImagePublishScenario.InputContent, TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.Publish();

        // Assert
        result.ShouldFail(2, problem);
        scenario.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_recipe_without_a_containerfile_is_refused_before_the_build()
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.Run("publish-image", "--commit", scenario.Commit, "--recipe", "other", "--inputs", scenario.Inputs, "--image", ImagePublishScenario.Image, "--", "rehearse", "{image}");

        // Assert
        result.ShouldFail(2, "The commit has no other/Containerfile or no other/SHA256SUMS.");
        scenario.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_build_that_reports_no_image_ID_stops_before_the_rehearsal()
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);
        scenario.BuiltId = "latest";

        // Act
        var result = await scenario.Publish();

        // Assert
        result.ShouldFail(2, "podman build reported no image ID.");
        scenario.Steps.ShouldBe(["build"]);
    }

    [Fact]
    public async Task A_push_that_reports_no_digest_stops_before_the_pull()
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);
        scenario.PushedDigest = null;

        // Act
        var result = await scenario.Publish();

        // Assert
        result.ShouldFail(2, "podman push reported no SHA-256 manifest digest.");
        scenario.Steps.ShouldBe(["build", "rehearse", "push"]);
    }

    [Fact]
    public async Task A_registry_copy_with_another_image_ID_is_refused_and_no_reference_is_printed()
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);
        scenario.PulledId = new string('3', 64);

        // Act
        var result = await scenario.Publish();

        // Assert
        result.ShouldFail(2, $"The registry serves another image at {ImagePublishScenario.Name}@{ImagePublishScenario.Digest} than the one that was rehearsed.");
        result.Output.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("--image", "registry.example.test/team/ci", "--image requires ")]
    [InlineData("--image", "registry.example.test/team/ci:2.0.0@sha256:2222222222222222222222222222222222222222222222222222222222222222", "--image requires ")]
    [InlineData("--image", "team/ci:2.0.0", "--image requires ")]
    [InlineData("--commit", "HEAD", "--commit requires ")]
    [InlineData("--commit", "abc123", "--commit requires ")]
    [InlineData("--source", "not a url", "--source requires ")]
    [InlineData("--source", "https://user:secret@forge.example.test/team/repo", "--source requires ")]
    [InlineData("--source", "https://forge.example.test/team/repo?token=secret", "--source requires ")]
    [InlineData("--source", "https://forge.example.test/team/repo#secret", "--source requires ")]
    [InlineData("--source", "http://forge.example.test/team/repo", "--source requires ")]
    [InlineData("{image}", "image", "The rehearsal must name {image}")]
    public async Task An_argument_that_is_not_what_its_option_needs_is_a_command_line_error(string argument, string value, string problem)
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);
        string[] arguments = ["publish-image", "--commit", scenario.Commit, "--recipe", ImagePublishScenario.Recipe, "--inputs", scenario.Inputs, "--image", ImagePublishScenario.Image, "--source", "https://forge.example.test/team/repo", "--", "rehearse", "{image}"];
        arguments[Array.IndexOf(arguments, argument) + (argument == "{image}" ? 0 : 1)] = value;

        // Act
        var result = await scenario.Run(arguments);

        // Assert
        result.ShouldFail(1, problem);
        result.Error.ShouldNotContain("secret", StringComparison.Ordinal);
        scenario.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_replacement_of_the_commit_does_not_change_what_is_built()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scenario = await ImagePublishScenario.Create(ct);
        scenario.Write(ImagePublishScenario.Recipe + "/Containerfile", "FROM other.example.test/base\n");
        await GitCheckout.CommitAll(scenario.Root, ct);
        var other = await RealProcess.Run("git", ["rev-parse", "HEAD"], scenario.Root, ct);
        await RealProcess.Run("git", ["reset", "--quiet", "--hard", scenario.Commit], scenario.Root, ct);
        await RealProcess.Run("git", ["replace", scenario.Commit, other.Trim()], scenario.Root, ct);

        // Act
        var result = await scenario.Publish();

        // Assert
        result.ShouldSucceed();
        scenario.Context["Containerfile"].ShouldBe("FROM scratch\nCOPY tools/input.bin /input.bin\n");
    }

    [Fact]
    public async Task The_line_ending_conversion_of_the_machine_does_not_change_what_is_built()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scenario = await ImagePublishScenario.Create(ct);
        await RealProcess.Run("git", ["config", "core.autocrlf", "true"], scenario.Root, ct);

        // Act
        var result = await scenario.Publish();

        // Assert
        result.ShouldSucceed();
        scenario.Context["Containerfile"].ShouldBe("FROM scratch\nCOPY tools/input.bin /input.bin\n");
    }

    [Fact]
    public async Task A_filter_that_rewrites_a_recipe_file_is_refused_before_the_build()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            // WHY: The filter is a sed command line.
            return;
        }

        var ct = TestContext.Current.CancellationToken;
        using var scenario = await ImagePublishScenario.Create(ct);
        await RealProcess.Run("git", ["config", "filter.rewrite.smudge", "sed s/scratch/other/"], scenario.Root, ct);
        await RealProcess.Run("git", ["config", "filter.rewrite.clean", "sed s/other/scratch/"], scenario.Root, ct);
        Directory.CreateDirectory(Path.Combine(scenario.Root, ".git/info"));
        await File.WriteAllTextAsync(Path.Combine(scenario.Root, ".git/info/attributes"), ImagePublishScenario.Recipe + "/Containerfile filter=rewrite\n", ct);

        // Act
        var result = await scenario.Publish();

        // Assert
        result.ShouldFail(2, "ci/image/Containerfile in the build context is not the content that the commit holds.");
        scenario.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_link_in_the_recipe_is_refused_before_the_build()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            // WHY: Creating a symbolic link needs a privilege on Windows.
            return;
        }

        var ct = TestContext.Current.CancellationToken;
        using var scenario = await ImagePublishScenario.Create(ct);
        File.CreateSymbolicLink(Path.Combine(scenario.Root, ImagePublishScenario.Recipe, "linked"), "/etc/hostname");
        await GitCheckout.CommitAll(scenario.Root, ct);
        var head = await RealProcess.Run("git", ["rev-parse", "HEAD"], scenario.Root, ct);

        // Act
        var result = await scenario.Run("publish-image", "--commit", head.Trim(), "--recipe", ImagePublishScenario.Recipe, "--inputs", scenario.Inputs, "--image", ImagePublishScenario.Image, "--", "rehearse", "{image}");

        // Assert
        result.ShouldFail(2, "ci/image/linked in the recipe is not a regular file, so the recipe cannot be built.");
        scenario.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_files_of_the_build_context_get_their_mode_from_the_commit_and_not_from_the_machine()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            // WHY: Windows has no file mode.
            return;
        }

        var ct = TestContext.Current.CancellationToken;
        using var scenario = await ImagePublishScenario.Create(ct);
        File.SetUnixFileMode(Path.Combine(scenario.Inputs, "tools/input.bin"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.OtherWrite);

        // Act
        var result = await scenario.Publish();

        // Assert
        result.ShouldSucceed();
        scenario.Modes["Containerfile"].ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        scenario.Modes["tools/input.bin"].ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
    }

    [Fact]
    public async Task A_login_from_a_variable_reaches_the_push_and_the_pull_in_a_private_file_that_is_removed_afterwards()
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.PublishWithLogin();

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldBe($"{ImagePublishScenario.Image}@{ImagePublishScenario.Digest}\n");
        var auth = Convert.ToBase64String(Encoding.UTF8.GetBytes(ImagePublishScenario.User + ":" + ImagePublishScenario.Password));
        scenario.AuthFileContent.ShouldBe("{\"auths\":{\"" + ImagePublishScenario.Name + "\":{\"auth\":\"" + auth + "\"}}}");
        scenario.Arguments["push"][^2..].ShouldBe([ImagePublishScenario.Id, "docker://" + ImagePublishScenario.Image]);
        scenario.Arguments["pull"].ShouldBe(["pull", "--authfile", scenario.AuthFile, ImagePublishScenario.Name + "@" + ImagePublishScenario.Digest]);
        scenario.Arguments["inspect"].ShouldNotContain("--authfile");
        File.Exists(scenario.AuthFile).ShouldBeFalse();
        if (!OperatingSystem.IsWindows())
        {
            scenario.AuthFileMode.ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        result.Error.ShouldContain($"Registry login: user {ImagePublishScenario.User} with the password from the variable {scenario.PasswordVariable}.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_password_of_a_login_reaches_no_program_as_an_argument_or_a_variable_and_no_output()
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.PublishWithLogin();

        // Assert
        result.ShouldSucceed();
        scenario.Steps.ShouldBe(["build", "rehearse", "push", "pull", "inspect"]);
        scenario.Exposures.ShouldBeEmpty();
        result.Output.ShouldNotContain(ImagePublishScenario.Password, StringComparison.Ordinal);
        result.Error.ShouldNotContain(ImagePublishScenario.Password, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("push")]
    [InlineData("pull")]
    [InlineData("inspect")]
    public async Task The_file_of_a_login_is_removed_when_a_step_fails(string failing)
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);
        scenario.FailingStep = failing;

        // Act
        var result = await scenario.PublishWithLogin();

        // Assert
        result.ShouldFail(2, "podman failed with exit 1.");
        scenario.AuthFile.ShouldNotBeEmpty();
        File.Exists(scenario.AuthFile).ShouldBeFalse();
        result.Error.ShouldNotContain(ImagePublishScenario.Password, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task A_login_whose_variable_holds_nothing_is_refused_before_the_build(string? password)
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.PublishWithLogin(password);

        // Assert
        result.ShouldFail(2, $"The variable {scenario.PasswordVariable} is not set or is empty.");
        scenario.Steps.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("first line\nsecond line")]
    [InlineData("with\ta tab")]
    [InlineData("ends with a line end\n")]
    public async Task A_password_with_a_control_character_is_refused_before_the_build_and_not_repeated(string password)
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.PublishWithLogin(password);

        // Assert
        result.ShouldFail(2, $"The variable {scenario.PasswordVariable} holds a control character or more than 4096 characters.");
        result.Error.ShouldNotContain("line", StringComparison.Ordinal);
        result.Error.ShouldNotContain("tab", StringComparison.Ordinal);
        scenario.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_password_longer_than_the_limit_is_refused_before_the_build()
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.PublishWithLogin(new string('p', 4097));

        // Assert
        result.ShouldFail(2, $"The variable {scenario.PasswordVariable} holds a control character or more than 4096 characters.");
        scenario.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_login_of_an_image_on_a_registry_port_names_the_repository_with_the_port()
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.PublishWithLogin(image: "registry.example.test:5000/team/ci:2.0.0");

        // Assert
        result.ShouldSucceed();
        scenario.AuthFileContent.ShouldStartWith("{\"auths\":{\"registry.example.test:5000/team/ci\":{", StringComparison.Ordinal);
        scenario.Arguments["pull"][^1].ShouldBe("registry.example.test:5000/team/ci@" + ImagePublishScenario.Digest);
    }

    [Theory]
    [InlineData("--registry-user", "publisher", "--registry-user and --registry-password-variable are given together or not at all.")]
    [InlineData("--registry-password-variable", "REGISTRY_PASSWORD", "--registry-user and --registry-password-variable are given together or not at all.")]
    public async Task One_half_of_a_login_is_a_command_line_error(string option, string value, string problem)
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.Run("publish-image", "--commit", scenario.Commit, "--recipe", ImagePublishScenario.Recipe, "--inputs", scenario.Inputs, "--image", ImagePublishScenario.Image, option, value, "--", "rehearse", "{image}");

        // Assert
        result.ShouldFail(1, problem);
        scenario.Steps.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("user:name", "REGISTRY_PASSWORD", "--registry-user requires ")]
    [InlineData("user name", "REGISTRY_PASSWORD", "--registry-user requires ")]
    [InlineData("", "REGISTRY_PASSWORD", "--registry-user requires ")]
    [InlineData("publisher", "1PASSWORD", "--registry-password-variable requires ")]
    [InlineData("publisher", "REGISTRY=PASSWORD", "--registry-password-variable requires ")]
    [InlineData("publisher", "", "--registry-password-variable requires ")]
    public async Task A_login_that_is_not_what_its_options_need_is_a_command_line_error(string user, string variable, string problem)
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.Run(
            "publish-image", "--commit", scenario.Commit, "--recipe", ImagePublishScenario.Recipe, "--inputs", scenario.Inputs, "--image", ImagePublishScenario.Image,
            "--registry-user", user, "--registry-password-variable", variable, "--", "rehearse", "{image}");

        // Assert
        result.ShouldFail(1, problem);
        scenario.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_login_no_file_is_written_and_the_output_names_the_login_that_podman_has()
    {
        // Arrange
        using var scenario = await ImagePublishScenario.Create(TestContext.Current.CancellationToken);

        // Act
        var result = await scenario.Publish();

        // Assert
        result.ShouldSucceed();
        scenario.Arguments["push"].ShouldNotContain("--authfile");
        scenario.Arguments["pull"].ShouldNotContain("--authfile");
        result.Error.ShouldContain("Registry login: the one that podman already has.", StringComparison.Ordinal);
    }
}
