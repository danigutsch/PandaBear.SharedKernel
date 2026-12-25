namespace SharedKernel.CI.Tool.Tests;

/// <summary>Guards the job image and Forgejo action pin rules of <c>ci verify-workflows</c>.</summary>
public sealed class WorkflowPinTests
{
    private const string Form = "<registry>/<name>:<tag>@sha256:<64 hex>";
    private const string Digest = "@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    [Fact]
    public async Task Literal_images_and_pinned_actions_pass_and_the_lint_follows()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithForgejoJob();

        // Act
        var result = await scenario.Verify("--workflows", ".forgejo/workflows");

        // Assert
        result.ShouldSucceed();
        scenario.Processes.Commands.ShouldBe(["actionlint -color -- .forgejo/workflows/check.yml"]);
    }

    [Fact]
    public async Task Without_the_lint_no_process_starts()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithForgejoJob();

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldBe("Verified the job image and action pins of 1 workflow file.\n");
        scenario.Processes.Calls.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("registry.example.test/team/ci")]
    [InlineData("registry.example.test/team/ci:1.2.3")]
    [InlineData("registry.example.test/team/ci" + Digest)]
    [InlineData("ci:1.2.3" + Digest)]
    [InlineData("team/ci:1.2.3" + Digest)]
    [InlineData("registry.example.test/team/ci:1.2.3" + Digest + "0")]
    [InlineData("registry.example.test/team/ci:1.2.3@sha256:0123456789ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef")]
    public async Task A_job_image_without_registry_tag_or_digest_is_refused_before_the_lint(string image)
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithForgejoJob(image);

        // Act
        var result = await scenario.Verify();

        // Assert
        result.ShouldFail(2, $".forgejo/workflows/check.yml:5: '{image}' is not the literal {Form}.");
        scenario.Processes.Calls.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("${{ vars.CI_IMAGE }}@sha256:${{ vars.CI_SHA256 }}")]
    [InlineData("registry.example.test/team/ci:1.2.3@sha256:${{ vars.CI_SHA256 }}")]
    [InlineData("${{ env.CI_IMAGE }}")]
    [InlineData("${{ matrix.image || 'registry.example.test/team/ci:1.2.3' }}")]
    [InlineData("${{ fromJSON(vars.IMAGES)[0] }}")]
    public async Task A_job_image_from_an_expression_is_refused(string image)
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithForgejoJob("'" + image + "'");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, $".forgejo/workflows/check.yml:5: '{image}' takes the image from an expression. Write the literal {Form}, or a matrix value whose listed values are such literals.");
    }

    [Fact]
    public async Task Container_and_service_images_of_a_github_workflow_are_checked()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithFile(".github/workflows/ci.yml", $"""
            on: push
            jobs:
              test:
                runs-on: ubuntu-latest
                container:
                  image: registry.example.test/team/ci:1.2.3
                services:
                  database:
                    image: {WorkflowPinScenario.Image}
                  cache:
                    image: docker.io/library/redis:8
                steps:
                  - uses: actions/checkout@v4

            """);

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, $".github/workflows/ci.yml:6: 'registry.example.test/team/ci:1.2.3' is not the literal {Form}.");
        result.Error.ShouldContain($".github/workflows/ci.yml:11: 'docker.io/library/redis:8' is not the literal {Form}.", StringComparison.Ordinal);
        result.Error.ShouldNotContain("actions/checkout", StringComparison.Ordinal, "The action pin manifest check covers GitHub actions.");
        result.Error.ShouldContain("2 workflow pin problems.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_container_without_an_image_is_refused()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithFile(".github/workflows/ci.yml", """
            on: push
            jobs:
              test:
                runs-on: ubuntu-latest
                container:
                  options: --user 1001
                steps:
                  - run: "true"

            """);

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, ".github/workflows/ci.yml:5: The container names no image.");
    }

    [Fact]
    public async Task A_matrix_image_passes_when_every_listed_value_is_a_literal()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithMatrixJob(WorkflowPinScenario.Image, WorkflowPinScenario.OtherImage);

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldSucceed();
    }

    [Fact]
    public async Task A_matrix_image_without_a_digest_is_refused_at_its_own_line()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithMatrixJob(WorkflowPinScenario.Image, "docker.io/library/node:26");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, $".forgejo/workflows/ci.yml:11: 'docker.io/library/node:26' is not the literal {Form}.");
    }

    [Theory]
    [InlineData("${{ matrix.node.missing }}")]
    [InlineData("${{ matrix.other }}")]
    [InlineData("${{ matrix.node }}")]
    public async Task A_matrix_image_that_no_listed_value_supplies_is_refused(string container)
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithMatrixJob(WorkflowPinScenario.Image, WorkflowPinScenario.OtherImage, container);

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, $".forgejo/workflows/ci.yml:12: '{container}' names a matrix value that the job's matrix does not list as a literal image in every entry.");
    }

    [Fact]
    public async Task A_matrix_include_entry_supplies_images_under_the_same_rule()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithFile(".github/workflows/ci.yml", $$$"""
            on: push
            jobs:
              test:
                runs-on: ubuntu-latest
                strategy:
                  matrix:
                    image: [{{{WorkflowPinScenario.Image}}}]
                    include:
                      - image: docker.io/library/node:26
                container: ${{ matrix.image }}
                steps:
                  - run: "true"

            """);

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, $".github/workflows/ci.yml:9: 'docker.io/library/node:26' is not the literal {Form}.");
    }

    [Theory]
    [InlineData("actions/checkout@v4 # v4")]
    [InlineData("actions/checkout@0123456789abcdef0123456789abcdef01234567 # v4")]
    [InlineData("https://forge.example.test/actions/checkout@v4 # v4")]
    [InlineData("https://forge.example.test/actions/checkout@0123456789abcdef0123456789abcdef0123456 # v4")]
    [InlineData("http://forge.example.test/actions/checkout@0123456789abcdef0123456789abcdef01234567 # v4")]
    [InlineData("https://user@forge.example.test/actions/checkout@0123456789abcdef0123456789abcdef01234567 # v4")]
    [InlineData("https://forge.example.test//checkout@0123456789abcdef0123456789abcdef01234567 # v4")]
    [InlineData("docker://registry.example.test/team/ci:1.2.3 # v4")]
    public async Task A_forgejo_action_that_is_not_an_absolute_URL_at_a_full_commit_is_refused(string action)
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithForgejoJob(action: action);

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, $".forgejo/workflows/check.yml:7: '{action[..^5]}' is not an absolute https URL of an action pinned to a full 40-character commit.");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" #")]
    public async Task A_forgejo_action_without_its_release_in_a_trailing_comment_is_refused(string comment)
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithForgejoJob(action: WorkflowPinScenario.Action + comment);

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, $".forgejo/workflows/check.yml:7: '{WorkflowPinScenario.Action}' needs its release as a trailing comment, such as '# v4'.");
    }

    [Fact]
    public async Task A_reusable_workflow_and_a_composite_action_on_forgejo_follow_the_action_rule()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario()
            .WithFile(".forgejo/workflows/call.yml", """
                on: push
                jobs:
                  local:
                    uses: ./.forgejo/workflows/reusable.yml
                  remote:
                    uses: team/workflows/.forgejo/workflows/build.yml@main

                """)
            .WithFile(".forgejo/actions/setup/action.yml", """
                runs:
                  using: composite
                  steps:
                    - uses: ./.forgejo/actions/other
                    - uses: actions/cache@v4

                """);

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, ".forgejo/workflows/call.yml:6: 'team/workflows/.forgejo/workflows/build.yml@main' is not an absolute https URL");
        result.Error.ShouldContain(".forgejo/actions/setup/action.yml:5: 'actions/cache@v4' is not an absolute https URL", StringComparison.Ordinal);
        result.Error.ShouldContain("2 workflow pin problems.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_job_that_an_alias_or_a_flow_mapping_writes_is_checked_like_any_other()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithFile(".forgejo/workflows/check.yml", $$"""
            on: push
            jobs:
              first: &job
                runs-on: docker
                container: {image: docker.io/library/node:26}
                steps: [{run: "true"}]
              second: *job
              third: {runs-on: docker, container: 'other:tag', steps: [{uses: actions/checkout@v4}]}

            """);

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, $".forgejo/workflows/check.yml:5: 'docker.io/library/node:26' is not the literal {Form}.");
        result.Error.ShouldContain($".forgejo/workflows/check.yml:8: 'other:tag' is not the literal {Form}.", StringComparison.Ordinal);
        result.Error.ShouldContain(".forgejo/workflows/check.yml:8: 'actions/checkout@v4' is not an absolute https URL", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("jobs:\n  check:\n    <<: {container: 'other:tag'}\n    steps: []\n", "check.yml:3: A merge key supplies fields that cannot be checked; write them out.")]
    [InlineData("jobs:\n  check:\n    container:\n      <<: {image: 'other:tag'}\n", "check.yml:4: A merge key supplies fields that cannot be checked; write them out.")]
    [InlineData("jobs: [\n", "check.yml:2: The file is not valid YAML")]
    [InlineData("on: push\n", "check.yml:1: The workflow has no jobs mapping, so no pin was checked.")]
    [InlineData("jobs:\n  check: text\n", "check.yml:2: The job is not a mapping, so no pin was checked.")]
    [InlineData("jobs:\n  check:\n    steps: {uses: x}\n", "check.yml:3: The steps are not a sequence of mappings, so no pin was checked.")]
    [InlineData("jobs:\n  check:\n    services: [a]\n", "check.yml:3: The services are not a mapping of mappings, so no pin was checked.")]
    [InlineData("jobs:\n  check:\n    container: [a]\n", "check.yml:3: The container names no image.")]
    [InlineData("jobs:\n  check:\n    strategy: {matrix: '${{ fromJSON(vars.M) }}'}\n    container: ${{ matrix.image }}\n", "check.yml:4: '${{ matrix.image }}' names a matrix value")]
    public async Task A_workflow_that_cannot_be_read_as_written_is_refused(string workflow, string problem)
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithFile(".forgejo/workflows/check.yml", workflow);

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, ".forgejo/workflows/" + problem);
    }

    [Fact]
    public async Task Deep_nesting_is_refused_instead_of_parsed()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithFile(".forgejo/workflows/check.yml", "jobs: " + new string('[', 80) + new string(']', 80) + "\n");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, ".forgejo/workflows/check.yml:1: The file nests deeper than 64 levels or holds more than 100000 YAML events.");
    }

    [Fact]
    public async Task A_checkout_without_a_workflow_directory_is_refused()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithFile("README.md", "text\n");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, "The root has no .github/workflows or .forgejo/workflows directory, so no pin was checked.");
    }

    [Fact]
    public async Task A_workflow_file_that_is_a_link_is_refused()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            // WHY: Creating a symbolic link needs a privilege on Windows.
            return;
        }

        using var scenario = new WorkflowPinScenario().WithForgejoJob().WithFile("elsewhere.yml", "jobs: {}\n");
        File.CreateSymbolicLink(Path.Combine(scenario.Root, ".forgejo/workflows/linked.yml"), Path.Combine(scenario.Root, "elsewhere.yml"));

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, ".forgejo/workflows/linked.yml:1: The file is a link, so it cannot be checked.");
    }
}
