namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// Tests the verify-action-pins command against workspaces with a manifest, workflows, and composite actions.
/// </summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class VerifyActionPinsCommandTests
{
    private const string CheckoutSha = "de0fac2e4500dabe0009e67214ff5f5447ce83dd";
    private const string OtherSha = "043fb46d1a93c77aae656e7c1c64a875d1fc6a0a";
    private const string Image = "registry.example.test/team/tool:1.2.3@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private const string Manifest = $$"""
        {
          "version": 1,
          "firstParty": ["owner/first-party"],
          "checkoutPaths": ["tool-source"],
          "actions": [
            { "repository": "actions/checkout", "sha": "{{CheckoutSha}}", "version": "v6.0.2" },
            { "repository": "github/codeql-action", "sha": "{{OtherSha}}", "version": "v4.1.0" }
          ]
        }
        """;

    [Fact]
    public async Task Verify_action_pins_accepts_pinned_commented_local_and_first_party_references()
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(
            Manifest,
            $"""
            jobs:
              build:
                steps:
                  - uses: actions/checkout@{CheckoutSha} # v6.0.2
                  - uses: ./.github/actions/local
                  - uses: github/codeql-action/upload-sarif@{OtherSha} # v4.1.0
                  - uses: owner/first-party/.github/actions/tool@{OtherSha}
                  # - uses: actions/unknown@main
            """,
            $"""
            runs:
              using: composite
              steps:
                - uses: 'actions/checkout@{CheckoutSha}' # v6.0.2
            """);

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0);
        result.StandardError.ShouldBe(string.Empty);
        result.StandardOutput.ShouldBe("Action pins match the manifest.\n");
    }

    [Theory]
    [InlineData("actions/checkout@v6", "'actions/checkout' must pin a full 40-character lowercase commit SHA, not 'v6'.")]
    [InlineData("actions/checkout@main", "'actions/checkout' must pin a full 40-character lowercase commit SHA, not 'main'.")]
    [InlineData("actions/checkout", "'actions/checkout' must pin a full 40-character lowercase commit SHA, not ''.")]
    [InlineData("actions/checkout@DE0FAC2E4500DABE0009E67214FF5F5447CE83DD", "'actions/checkout' must pin a full 40-character lowercase commit SHA, not 'DE0FAC2E4500DABE0009E67214FF5F5447CE83DD'.")]
    [InlineData("docker://alpine:3", "'docker://alpine:3' is a container reference, which the manifest cannot approve.")]
    [InlineData($"actions/setup-dotnet@{CheckoutSha} # v5.2.0", "'actions/setup-dotnet' is not in the action pin manifest.")]
    [InlineData($"actions/checkout@{OtherSha} # v6.0.2", $"'actions/checkout' pins {OtherSha} but the manifest approves {CheckoutSha} (v6.0.2).")]
    [InlineData($"actions/checkout@{CheckoutSha}", "'actions/checkout' needs the trailing comment '# v6.0.2'.")]
    [InlineData($"actions/checkout@{CheckoutSha} # v6", "'actions/checkout' needs the trailing comment '# v6.0.2'.")]
    [InlineData("owner/first-party@v1", "'owner/first-party' must pin a full 40-character lowercase commit SHA, not 'v1'.")]
    public async Task Verify_action_pins_rejects_a_reference_that_the_manifest_does_not_approve(string reference, string expectedMessage)
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(Manifest, $"jobs:\n  build:\n    steps:\n      - uses: {reference}\n", null);

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardOutput.ShouldBe(string.Empty);
        result.StandardError.ShouldBe(
            "Action pin verification failed:\n"
            + $"- .github/workflows/ci.yml: Line 4: {expectedMessage}\n");
    }

    [Fact]
    public async Task Verify_action_pins_checks_composite_actions_and_names_their_path()
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(
            Manifest,
            "jobs: {}\n",
            "runs:\n  steps:\n    - uses: actions/checkout@main\n");

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("- .github/actions/local/action.yml: Line 3:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_action_pins_reads_a_manifest_from_another_location()
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(Manifest, $"jobs:\n  build:\n    steps:\n      - uses: actions/checkout@{CheckoutSha} # v6.0.2\n", null);
        workspace.DeleteFile(".github/action-pins.json");
        workspace.WriteFile("shared/pins.json", Manifest);

        // Act
        var result = await LinkTestRepository.Run(
            workspace,
            ["verify-action-pins", "--manifest", "shared/pins.json", "--root", workspace.RootPath],
            TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("{ \"version\": 2, \"firstParty\": [], \"actions\": [] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [{ \"repository\": \"actions/checkout\", \"sha\": \"v6\", \"version\": \"v6\" }] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [{ \"repository\": \"checkout\", \"sha\": \"de0fac2e4500dabe0009e67214ff5f5447ce83dd\", \"version\": \"v6\" }] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [{ \"repository\": \"actions/checkout\", \"sha\": \"de0fac2e4500dabe0009e67214ff5f5447ce83dd\", \"version\": \"\" }] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [{ \"repository\": \"actions/checkout\", \"sha\": \"de0fac2e4500dabe0009e67214ff5f5447ce83dd\", \"version\": \"v6\" }, { \"repository\": \"Actions/Checkout\", \"sha\": \"de0fac2e4500dabe0009e67214ff5f5447ce83dd\", \"version\": \"v6\" }] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [], \"extra\": true }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [], \"checkoutPaths\": [\".github/actions\"] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [], \"checkoutPaths\": [\".github\"] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [], \"checkoutPaths\": [\"../other\"] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [], \"checkoutPaths\": [\"a/./b\"] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [], \"checkoutPaths\": [\"tool-source/\"] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [], \"checkoutPaths\": [\"\"] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [], \"checkoutPaths\": null }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [], \"checkoutPaths\": [null] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [], \"checkoutPaths\": [\".GitHub\"] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [], \"checkoutPaths\": [\".github.\"] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [], \"checkoutPaths\": [\".git\"] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [], \"checkoutPaths\": [\".Git/hooks\"] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [], \"checkoutPaths\": [\"...\"] }")]
    [InlineData("{ \"version\": 1, \"firstParty\": [], \"actions\": [], \"checkoutPaths\": [\"a/.../b\"] }")]
    [InlineData("not json")]
    public async Task Verify_action_pins_fails_for_an_invalid_manifest(string manifest)
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(Manifest, "jobs: {}\n", null);
        workspace.WriteFile(".github/action-pins.json", manifest);

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldStartWith("repo: ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_action_pins_fails_when_the_manifest_is_missing()
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(Manifest, "jobs: {}\n", null);
        workspace.DeleteFile(".github/action-pins.json");

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldBe("repo: The action pin manifest does not exist.\n");
    }

    [Fact]
    public async Task Verify_action_pins_rejects_a_tag_reference_with_trailing_white_space()
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(Manifest, "jobs:\n  build:\n    steps:\n      - uses: actions/checkout@v6   \n", null);

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("'actions/checkout' must pin a full 40-character lowercase commit SHA, not 'v6'.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("      - uses:\n          actions/checkout@v6", "Line 5:")]
    [InlineData("      - { uses: actions/checkout@v6 }", "Line 4:")]
    [InlineData("      - \"uses\": actions/checkout@v6", "Line 4:")]
    [InlineData("      - 'uses': actions/checkout@v6", "Line 4:")]
    [InlineData("      - name: x\n        uses: >-\n          actions/checkout@v6", "Line 5:")]
    public async Task Verify_action_pins_checks_a_reference_however_the_step_writes_it(string steps, string expectedLine)
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(Manifest, $"jobs:\n  build:\n    steps:\n{steps}\n", null);

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain(expectedLine + " 'actions/checkout' must pin a full 40-character lowercase commit SHA, not 'v6'.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData($"      - {{ uses: actions/checkout@{CheckoutSha} }} # v6.0.2")]
    [InlineData($"      - uses: >-\n          actions/checkout@{CheckoutSha}\n        # v6.0.2")]
    public async Task Verify_action_pins_rejects_an_approved_commit_whose_version_comment_does_not_trail_it(string steps)
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(Manifest, $"jobs:\n  build:\n    steps:\n{steps}\n", null);

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("'actions/checkout' needs the trailing comment '# v6.0.2'.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_action_pins_ignores_a_uses_key_that_is_no_step_or_job_reference()
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(
            Manifest,
            "jobs:\n  build:\n    steps:\n      - name: x\n        with: { uses: actions/checkout@v6 }\n        run: \"echo uses: actions/checkout@v6\"\n",
            null);

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("jobs:\n  build:\n    steps:\n      - name: \"a #\", uses: actions/checkout@v6\n", "Line 4: The file is not valid YAML")]
    [InlineData("name: x\n", "Line 1: The workflow has no jobs mapping, so no pin was checked.")]
    [InlineData("jobs:\n  build:\n    steps: actions/checkout@v6\n", "Line 3: The steps are not a sequence of mappings, so no pin was checked.")]
    [InlineData("jobs:\n  build:\n    Uses: actions/checkout@v6\n", "Line 3: The key 'Uses' differs from 'uses' only in case, so it cannot be checked.")]
    [InlineData("jobs:\n  build:\n    steps:\n      - uses: [actions/checkout@v6]\n", "Line 4: '' must pin a full 40-character lowercase commit SHA, not ''.")]
    public async Task Verify_action_pins_reports_a_workflow_that_it_cannot_check(string workflow, string expected)
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(Manifest, workflow, null);

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("- .github/workflows/ci.yml: " + expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("docker://other:tag", "Line 3: 'docker://other:tag' is not docker:// followed by the literal <registry>/<name>:<tag>@sha256:<64 hex>.")]
    [InlineData("Dockerfile", "Line 3: 'Dockerfile' is not docker:// followed by the literal <registry>/<name>:<tag>@sha256:<64 hex>.")]
    [InlineData("[a]", "Line 3: The action names no image.")]
    public async Task Verify_action_pins_rejects_a_docker_action_whose_image_is_no_literal(string image, string expected)
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(Manifest, "jobs: {}\n", $"runs:\n  using: docker\n  image: {image}\n");

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldBe("Action pin verification failed:\n- .github/actions/local/action.yml: " + expected + "\n");
    }

    [Fact]
    public async Task Verify_action_pins_rejects_a_docker_action_without_an_image()
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(Manifest, "jobs: {}\n", "runs:\n  using: docker\n");

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldBe("Action pin verification failed:\n- .github/actions/local/action.yml: Line 2: The action names no image.\n");
    }

    [Fact]
    public async Task Verify_action_pins_accepts_a_docker_action_with_a_literal_image_and_an_action_of_another_kind()
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(Manifest, "jobs: {}\n", $"runs:\n  using: docker\n  image: docker://{Image}\n");
        workspace.WriteFile(".github/actions/script/action.yaml", "runs:\n  using: node24\n  main: index.js\n");

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("./tools/action")]
    [InlineData("./")]
    [InlineData("./.github/actions/missing")]
    [InlineData("./.github/actions/../actions/local")]
    [InlineData("./.github/actions//local")]
    [InlineData("./.github/actionsX/local")]
    [InlineData("./.github/workflows/ci.yml")]
    [InlineData("./other/.github/actions/local")]
    public async Task Verify_action_pins_rejects_a_local_step_reference_to_no_action_that_it_read(string reference)
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(
            Manifest,
            $"jobs:\n  build:\n    steps:\n      - uses: {reference}\n",
            "runs:\n  using: composite\n  steps: []\n");
        workspace.WriteFile(".github/actions/missing/Dockerfile", "FROM other\n");
        workspace.WriteFile("tools/action/action.yml", "runs:\n  using: docker\n  image: docker://other\n");

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldBe(
            "Action pin verification failed:\n"
            + $"- .github/workflows/ci.yml: Line 4: '{reference}' is a local reference to no action or workflow file that this check read.\n");
    }

    [Theory]
    [InlineData("./.github/workflows/missing.yml")]
    [InlineData("./.github/actions/local")]
    [InlineData("./tool-source/.github/workflows/ci.yml")]
    public async Task Verify_action_pins_rejects_a_local_job_reference_to_no_workflow_that_it_read(string reference)
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(
            Manifest,
            $"jobs:\n  call:\n    uses: {reference}\n",
            "runs:\n  using: composite\n  steps: []\n");

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain($"Line 3: '{reference}' is a local reference to no action or workflow file that this check read.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_action_pins_accepts_a_local_workflow_and_an_action_below_the_path_of_a_checkout_step()
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(
            Manifest,
            $"""
            jobs:
              call:
                uses: ./.github/workflows/other.yaml
              build:
                steps:
                  - uses: actions/checkout@{CheckoutSha} # v6.0.2
                    with:
                      path: tool-source
                  - uses: ./tool-source/.github/actions/setup
              between:
                steps:
                  - uses: actions/checkout@{CheckoutSha} # v6.0.2
                  - uses: actions/checkout@{CheckoutSha} # v6.0.2
                    with:
                      path: tool-source
                  - uses: actions/checkout@{CheckoutSha} # v6.0.2
                    with:
                      path: other/place
                  - uses: ./tool-source/.github/actions/setup
              gated:
                steps:
                  - if: inputs.review == 'true'
                    uses: actions/checkout@{CheckoutSha} # v6.0.2
                    with:
                      path: tool-source
                  - if: inputs.review == 'true'
                    uses: ./tool-source/.github/actions/setup
            """,
            null);
        workspace.WriteFile(".github/workflows/other.yaml", "jobs: {}\n");

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0);
        result.StandardError.ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData("path: other")]
    [InlineData("path: ${{ inputs.path }}")]
    [InlineData("path: ../tool-source")]
    [InlineData("path: .")]
    [InlineData("repository: owner/name")]
    public async Task Verify_action_pins_rejects_a_local_reference_that_no_checkout_step_of_the_job_places(string with)
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(
            Manifest,
            $"""
            jobs:
              other:
                steps:
                  - uses: actions/checkout@{CheckoutSha} # v6.0.2
                    with:
                      path: tool-source
              build:
                steps:
                  - uses: actions/checkout@{CheckoutSha} # v6.0.2
                    with:
                      {with}
                  - uses: github/codeql-action/init@{OtherSha} # v4.1.0
                    with:
                      path: tool-source
                  - uses: ./tool-source/.github/actions/setup
            """,
            null);

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("'./tool-source/.github/actions/setup' is a local reference to no action or workflow file that this check read.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_action_pins_checks_yaml_extensions_mixed_case_repositories_and_reusable_workflow_paths()
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(
            Manifest,
            $"jobs:\n  call:\n    uses: Actions/Checkout/.github/workflows/x.yml@{CheckoutSha} # v6.0.2\n",
            null);
        workspace.WriteFile(".github/workflows/other.yaml", "jobs:\n  a:\n    steps:\n      - uses: actions/checkout@main\n");

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldBe(
            "Action pin verification failed:\n"
            + "- .github/workflows/other.yaml: Line 4: 'actions/checkout' must pin a full 40-character lowercase commit SHA, not 'main'.\n",
            "The mixed-case reusable workflow reference matches the manifest and only the .yaml file fails.");
    }

    [Theory]
    [InlineData("      - uses: ./tool-source/.github/actions/setup\n      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n", "Line 4:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        if: false\n        with:\n          path: tool-source\n      - uses: ./tool-source/.github/actions/setup\n", "Line 8:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tools\n      - uses: ./tools/action\n", "Line 7:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        if: inputs.a\n        with:\n          path: tool-source\n      - uses: ./tool-source/.github/actions/setup\n        if: inputs.b\n", "Line 8:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        if: [a]\n        with:\n          path: tool-source\n      - uses: ./tool-source/.github/actions/setup\n", "Line 8:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: ./tool-source/../evil/action\n", "Line 7:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: ./tool-source/./a\n", "Line 7:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: ./tool-source//a\n", "Line 7:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        if: false\n        with:\n          path: tool-source\n      - uses: &u ./tool-source/evil\n        if: false\n      - uses: *u\n", "Line 8:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        if: false\n        with:\n          path: tool-source\n      - name: &u ./tool-source/evil\n        if: false\n        run: \"true\"\n      - uses: *u\n", "Line 8:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: actions/checkout@{0} # v6.0.2\n      - uses: ./tool-source/evil\n", "Line 8:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source/sub\n      - uses: ./tool-source/sub/evil\n", "Line 10:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: ${{{{ inputs.p }}}}\n      - uses: ./tool-source/evil\n", "Line 10:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        continue-on-error: true\n        with:\n          path: tool-source\n      - uses: ./tool-source/a\n", "Line 8:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - &s\n        uses: ./tool-source/act\n      - uses: actions/checkout@{0} # v6.0.2\n        continue-on-error: true\n        with:\n          path: tool-source\n      - *s\n", "Line 8:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source/act\n      - uses: ./tool-source/act\n", "Line 10:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source/act/dist\n      - uses: ./tool-source/act\n", "Line 10:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: Tool-Source\n      - uses: ./tool-source/act\n", "Line 10:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source.\n      - uses: ./tool-source/act\n", "Line 10:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          <<: {{ ref: main }}\n          path: tool-source\n      - uses: ./tool-source/act\n", "Line 8:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: ./tool-source/act\n        if: always()\n", "Line 7:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: ./tool-source/act\n        if: \"!success()\"\n", "Line 7:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: ./tool-source/act\n        if: success() || true\n", "Line 7:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: actions/checkout/.@{0} # v6.0.2\n      - uses: ./tool-source/act\n", "Line 8:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: Actions/Checkout/sub@{0} # v6.0.2\n        with:\n          path: tool-source/act\n      - uses: ./tool-source/act\n", "Line 10:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: ./tool-source/act\n        if: ${{{{ !Cancelled () }}}}\n", "Line 7:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: ./tool-source/act\n        if: [a]\n", "Line 7:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        if: failure()\n        with:\n          path: tool-source\n      - uses: ./tool-source/act\n        if: failure()\n", "Line 8:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        if: [a]\n        with:\n          path: tool-source\n      - uses: ./tool-source/a\n        if: [a]\n", "Line 8:")]
    [InlineData("      - uses: actions/checkout@{0} # v6.0.2\n        with:\n          path: tool-source\n      - uses: ./tool-source\n", "Line 7:")]
    public async Task Verify_action_pins_rejects_a_local_reference_whose_checkout_is_late_conditional_or_not_in_the_manifest(string steps, string expectedLine)
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(Manifest, "jobs:\n  build:\n    steps:\n" + string.Format(System.Globalization.CultureInfo.InvariantCulture, steps, CheckoutSha), null);
        workspace.WriteFile("tools/action/action.yml", "runs:\n  using: docker\n  image: docker://other\n");

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain(expectedLine + " './", StringComparison.Ordinal);
        result.StandardError.ShouldContain("is a local reference to no action or workflow file that this check read.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("        with:\n          path: .github/actions/local\n")]
    [InlineData("        with:\n          path: .GitHub\n")]
    [InlineData("        with:\n          path: .github/actions/local/dist\n")]
    [InlineData("        with:\n          path: ${{ inputs.path }}\n")]
    [InlineData("        with:\n          repository: owner/other\n")]
    public async Task Verify_action_pins_rejects_a_local_action_that_an_earlier_checkout_can_replace(string with)
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(
            Manifest,
            $"jobs:\n  build:\n    steps:\n      - uses: actions/checkout@{CheckoutSha} # v6.0.2\n      - uses: actions/checkout@{CheckoutSha} # v6.0.2\n{with}      - uses: ./.github/actions/local\n",
            "runs:\n  using: composite\n  steps: []\n");

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("'./.github/actions/local' is a local reference to no action or workflow file that this check read.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_action_pins_accepts_a_local_action_after_checkouts_that_leave_it_alone()
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(
            Manifest,
            $"jobs:\n  build:\n    steps:\n      - uses: actions/checkout@{CheckoutSha} # v6.0.2\n        with:\n          ref: ${{{{ github.sha }}}}\n      - uses: actions/checkout@{CheckoutSha} # v6.0.2\n        with:\n          repository: owner/other\n          path: tool-source\n      - uses: ./.github/actions/local\n      - uses: actions/checkout@{CheckoutSha} # v6.0.2\n        with:\n          path: .github/actions/local\n",
            "runs:\n  using: composite\n  steps: []\n");

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
    }

    [Theory]
    [InlineData("jobs:\n  build:\n    steps:\n      - uses: actions/checkout@main\n        !!str uses: actions/checkout@{0} # v6.0.2\n", "Line 5: The key 'uses' carries a tag, so it cannot be checked.")]
    [InlineData("jobs:\n  a:\n    uses: ./.github/workflows/missing.yml\n!!str jobs: {{}}\n", "Line 4: The key 'jobs' carries a tag, so it cannot be checked.")]
    public async Task Verify_action_pins_reports_a_checked_key_that_carries_a_tag(string workflow, string expected)
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(Manifest, string.Format(System.Globalization.CultureInfo.InvariantCulture, workflow, CheckoutSha), null);

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("- .github/workflows/ci.yml: " + expected, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_action_pins_lists_the_problems_of_a_file_in_line_order()
    {
        // Arrange
        using var workspace = ActionPinTestWorkspace.Create(
            Manifest,
            "jobs:\n  a:\n    steps:\n      - uses: actions/checkout@v1\n  b:\n    uses: actions/checkout@v2\n    steps:\n      - uses: actions/checkout@v3\n",
            null);

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        var lines = result.StandardError.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        lines.Length.ShouldBe(4);
        lines[1].ShouldContain("Line 4:", StringComparison.Ordinal);
        lines[2].ShouldContain("Line 6:", StringComparison.Ordinal);
        lines[3].ShouldContain("Line 8:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_action_pins_fails_when_the_root_has_no_workflows_directory()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        workspace.WriteFile(".github/action-pins.json", Manifest);

        // Act
        var result = await LinkTestRepository.Run(workspace, ["verify-action-pins", "--root", workspace.RootPath], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldBe("repo: The root has no .github/workflows directory, so no action pin was checked.\n");
    }
}
