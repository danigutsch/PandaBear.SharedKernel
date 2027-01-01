namespace SharedKernel.CI.Tool.Tests;

/// <summary>Guards the job image and Forgejo action pin rules of <c>ci verify-workflows</c>.</summary>
[TestScope(TestScope.Architecture)]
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
        using var scenario = new WorkflowPinScenario().WithForgejoJob('"' + image + '"');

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

                """)
            .WithFile(".forgejo/workflows/reusable.yml", "on: workflow_call\njobs: {}\n")
            .WithFile(".forgejo/actions/other/action.yml", "runs:\n  using: composite\n  steps: []\n");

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

    [Fact]
    public async Task A_forgejo_workflow_in_a_subdirectory_is_checked_and_a_github_one_is_not_a_workflow()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario()
            .WithForgejoJob()
            .WithFile(".forgejo/workflows/nested/more.yml", "jobs:\n  a:\n    container: other:tag\n")
            .WithFile(".github/workflows/ci.yml", "on: push\njobs:\n  a:\n    runs-on: ubuntu-latest\n    steps: []\n")
            .WithFile(".github/workflows/data/values.yml", "container: other:tag\n");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, $".forgejo/workflows/nested/more.yml:3: 'other:tag' is not the literal {Form}.");
        result.Error.ShouldContain("1 workflow pin problem.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_gitea_directories_follow_the_forgejo_rules()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario()
            .WithFile(".gitea/workflows/ci.yml", "jobs:\n  a:\n    container: other:tag\n    steps:\n      - uses: actions/checkout@v4\n")
            .WithFile(".gitea/actions/setup/action.yml", "runs:\n  using: composite\n  steps:\n    - uses: actions/cache@v4\n");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, $".gitea/workflows/ci.yml:3: 'other:tag' is not the literal {Form}.");
        result.Error.ShouldContain(".gitea/workflows/ci.yml:5: 'actions/checkout@v4' is not an absolute https URL", StringComparison.Ordinal);
        result.Error.ShouldContain(".gitea/actions/setup/action.yml:4: 'actions/cache@v4' is not an absolute https URL", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("./tools/action")]
    [InlineData("./.forgejo/actions/../../tools/action")]
    [InlineData("./.forgejo/actionsX/setup")]
    [InlineData("./")]
    [InlineData("./.forgejo/actions/missing")]
    [InlineData("./.forgejo/actions//setup")]
    [InlineData("./.forgejo/actions/setup\\..\\other")]
    [InlineData("./.forgejo/actions/%73etup")]
    [InlineData("./.forgejo/workflows/nested")]
    [InlineData("./.forgejo/workflows/check.yml")]
    public async Task A_local_action_that_the_check_did_not_read_is_refused(string action)
    {
        // Arrange
        using var scenario = new WorkflowPinScenario()
            .WithForgejoJob(action: action)
            .WithFile(".forgejo/actions/missing/Dockerfile", "FROM other\n")
            .WithFile(".forgejo/workflows/nested/action.yml", "jobs: {}\nruns:\n  using: docker\n  image: docker://other\n");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, $".forgejo/workflows/check.yml:7: '{action}' is a local reference to no action or workflow file that this check read.");
    }

    [Theory]
    [InlineData("docker://other:tag", "'docker://other:tag' is not docker:// followed by the literal")]
    [InlineData("Dockerfile", "'Dockerfile' is not docker:// followed by the literal")]
    [InlineData("[a]", "The action names no image.")]
    public async Task A_docker_action_whose_image_is_no_literal_is_refused(string image, string problem)
    {
        // Arrange
        using var scenario = new WorkflowPinScenario()
            .WithForgejoJob()
            .WithFile(".forgejo/actions/tool/action.yaml", $"runs:\n  using: docker\n  image: {image}\n");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, ".forgejo/actions/tool/action.yaml:3: " + problem);
    }

    [Fact]
    public async Task A_docker_action_with_a_literal_image_and_an_action_of_another_kind_pass()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario()
            .WithForgejoJob()
            .WithFile(".forgejo/actions/tool/action.yml", $"runs:\n  using: docker\n  image: docker://{WorkflowPinScenario.Image}\n")
            .WithFile(".forgejo/actions/script/action.yml", "runs:\n  using: node20\n  main: index.js\n");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldBe("Verified the job image and action pins of 3 workflow files.\n");
    }

    [Fact]
    public async Task An_action_without_a_runs_mapping_is_refused()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithForgejoJob().WithFile(".forgejo/actions/tool/action.yml", "name: tool\n");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, ".forgejo/actions/tool/action.yml:1: The action has no runs mapping, so no pin was checked.");
    }

    [Fact]
    public async Task A_linked_action_file_and_a_linked_directory_are_refused()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            // WHY: Creating a symbolic link needs a privilege on Windows.
            return;
        }

        using var scenario = new WorkflowPinScenario()
            .WithForgejoJob()
            .WithFile("elsewhere/action.yml", "runs:\n  using: composite\n  steps:\n    - uses: actions/cache@v4\n")
            .WithFile(".forgejo/actions/real/action.yml", "runs:\n  using: composite\n  steps: []\n");
        File.CreateSymbolicLink(Path.Combine(scenario.Root, ".forgejo/actions/real/action.yaml"), Path.Combine(scenario.Root, "elsewhere/action.yml"));
        Directory.CreateSymbolicLink(Path.Combine(scenario.Root, ".forgejo/actions/linked"), Path.Combine(scenario.Root, "elsewhere"));
        Directory.CreateSymbolicLink(Path.Combine(scenario.Root, ".forgejo/workflows/linked"), Path.Combine(scenario.Root, "elsewhere"));

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, ".forgejo/actions/real/action.yaml:1: The file is a link, so it cannot be checked.");
        result.Error.ShouldContain(".forgejo/actions/linked:1: The directory is a link, so it cannot be checked.", StringComparison.Ordinal);
        result.Error.ShouldContain(".forgejo/workflows/linked:1: The directory is a link, so it cannot be checked.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("jobs:\n  a:\n    Container: other:tag\n", "check.yml:3: The key 'Container' differs from 'container' only in case, so it cannot be checked.")]
    [InlineData("jobs:\n  a:\n    Services: {db: {image: 'other:tag'}}\n", "check.yml:3: The key 'Services' differs from 'services' only in case, so it cannot be checked.")]
    [InlineData("Jobs:\n  a: {}\n", "check.yml:1: The key 'Jobs' differs from 'jobs' only in case, so it cannot be checked.")]
    [InlineData("jobs:\n  a:\n    steps:\n      - Uses: actions/checkout@v4\n", "check.yml:4: The key 'Uses' differs from 'uses' only in case, so it cannot be checked.")]
    [InlineData("jobs:\n  a:\n    strategy:\n      matrix:\n        image: [registry.example.test/team/ci:1.2.3@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef]\n        include:\n          - Image: other:tag\n    container: ${{ matrix.image }}\n", "check.yml:7: The key 'Image' differs from 'image' only in case, so it cannot be checked.")]
    [InlineData("jobs:\n  a:\n    strategy:\n      matrix:\n        image: [registry.example.test/team/ci:1.2.3@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef]\n        IMAGE: ['other:tag']\n    container: ${{ matrix.image }}\n", "check.yml:6: The key 'IMAGE' differs from 'image' only in case, so it cannot be checked.")]
    public async Task A_key_that_differs_from_a_checked_one_only_in_case_is_refused(string workflow, string problem)
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithFile(".forgejo/workflows/check.yml", workflow);

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, ".forgejo/workflows/" + problem);
    }

    [Fact]
    public async Task A_matrix_whose_include_entries_alone_supply_the_image_needs_it_in_every_entry()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithFile(".forgejo/workflows/check.yml", $$$"""
            jobs:
              a:
                strategy:
                  matrix:
                    include:
                      - image: {{{WorkflowPinScenario.Image}}}
                      - os: other
                container: ${{ matrix.image }}

            """);

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, ".forgejo/workflows/check.yml:8: '${{ matrix.image }}' names a matrix value");
    }

    [Theory]
    [InlineData("\r")]
    [InlineData("\u0085")]
    public async Task A_file_with_other_line_breaks_is_refused_without_a_crash(string lineBreak)
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithFile(
            ".forgejo/workflows/check.yml",
            $"jobs:\n  a:\n    steps:\n      - uses: {WorkflowPinScenario.Action} # v4\n".Replace("\n", lineBreak, StringComparison.Ordinal));

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, ".forgejo/workflows/check.yml:1: The file has line breaks other than LF and CRLF, so its lines cannot be told apart.");
    }

    [Fact]
    public async Task An_extension_in_capitals_is_checked_too()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithForgejoJob().WithFile(".forgejo/workflows/other.YML", "jobs:\n  a:\n    container: other:tag\n");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, $".forgejo/workflows/other.YML:3: 'other:tag' is not the literal {Form}.");
    }

    [Fact]
    public async Task A_missing_workflows_directory_is_refused()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithForgejoJob();

        // Act
        var result = await scenario.Verify("--no-lint", "--workflows", "ci/workflows");

        // Assert
        result.ShouldFail(2, "--workflows is not an existing directory: ci/workflows");
    }

    [Fact]
    public async Task A_workflow_directory_without_a_workflow_file_is_refused()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithFile(".github/workflows/README.md", "text\n");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, "The workflow directories hold no workflow file, so no pin was checked.");
    }

    [Fact]
    public async Task A_line_break_in_a_file_name_cannot_start_a_line_of_its_own()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            // WHY: A Windows file name cannot hold a line break.
            return;
        }

        using var scenario = new WorkflowPinScenario().WithFile(".forgejo/workflows/a\nfake.yml:1: fine.yml", "jobs:\n  a:\n    container: other:tag\n");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, "1 workflow pin problem.");
        result.Error.ShouldNotContain("\nfake.yml", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_local_action_and_a_local_workflow_that_the_check_read_pass()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario()
            .WithForgejoJob(action: "./.forgejo/actions/setup")
            .WithFile(".forgejo/actions/setup/action.yml", "runs:\n  using: composite\n  steps: []\n")
            .WithFile(".forgejo/workflows/caller.yml", "jobs:\n  call:\n    uses: ./.forgejo/workflows/check.yml\n");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldSucceed();
    }

    [Theory]
    [InlineData("./.forgejo/workflows/other.txt")]
    [InlineData("./.forgejo/workflows/missing.yml")]
    [InlineData("./.forgejo/workflows/check.yml@main")]
    [InlineData("./.forgejo/actions/setup")]
    public async Task A_local_workflow_that_the_check_did_not_read_is_refused(string workflow)
    {
        // Arrange
        using var scenario = new WorkflowPinScenario()
            .WithForgejoJob()
            .WithFile(".forgejo/actions/setup/action.yml", "runs:\n  using: composite\n  steps: []\n")
            .WithFile(".forgejo/workflows/other.txt", "jobs:\n  a:\n    container: other:tag\n")
            .WithFile(".forgejo/workflows/caller.yml", $"jobs:\n  call:\n    uses: {workflow}\n");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, $".forgejo/workflows/caller.yml:3: '{workflow}' is a local reference to no action or workflow file that this check read.");
    }

    [Fact]
    public async Task A_docker_action_without_an_image_is_refused()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithForgejoJob().WithFile(".forgejo/actions/tool/action.yml", "runs:\n  using: Docker\n");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, ".forgejo/actions/tool/action.yml:2: The action names no image.");
    }

    [Fact]
    public async Task A_number_sign_in_another_value_of_the_line_is_no_release_comment()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithFile(
            ".forgejo/workflows/check.yml",
            $"jobs:\n  a:\n    steps:\n      - {{uses: '{WorkflowPinScenario.Action}', name: ' # v4'}}\n");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, "needs its release as a trailing comment, such as '# v4'.");
    }

    [Fact]
    public async Task A_workflows_directory_without_a_workflow_file_is_refused_beside_one_that_has_some()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithForgejoJob().WithFile("ci/workflows/README.md", "text\n");

        // Act
        var result = await scenario.Verify("--no-lint", "--workflows", "ci/workflows");

        // Assert
        result.ShouldFail(2, "--workflows holds no workflow file: ci/workflows");
    }

    [Fact]
    public async Task An_include_entry_without_the_image_is_refused_beside_listed_values()
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithFile(".forgejo/workflows/check.yml", $$$"""
            jobs:
              a:
                strategy:
                  matrix:
                    image: [{{{WorkflowPinScenario.Image}}}]
                    os: [a]
                    include:
                      - os: b
                container: ${{ matrix.image }}

            """);

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, ".forgejo/workflows/check.yml:9: '${{ matrix.image }}' names a matrix value");
    }

    [Theory]
    [InlineData("|-")]
    [InlineData(">-")]
    public async Task A_comment_on_the_line_after_a_block_scalar_action_is_no_release_comment(string style)
    {
        // Arrange
        using var scenario = new WorkflowPinScenario().WithFile(
            ".forgejo/workflows/check.yml",
            $"jobs:\n  a:\n    steps:\n      - uses: {style}\n          {WorkflowPinScenario.Action}\n        # v4\n");

        // Act
        var result = await scenario.Verify("--no-lint");

        // Assert
        result.ShouldFail(2, "needs its release as a trailing comment, such as '# v4'.");
    }
}
