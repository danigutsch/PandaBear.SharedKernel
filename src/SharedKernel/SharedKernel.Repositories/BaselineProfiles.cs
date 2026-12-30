namespace SharedKernel.Repositories;

/// <summary>
/// The embedded generic baseline content. It names no forge, owner, host, or registry; the consumer picks each target
/// path. Content may use the variables <c>@@repositoryName@@</c> and <c>@@defaultBranch@@</c>.
/// </summary>
internal static class BaselineProfiles
{
    private const string Gitattributes = """
        * text=auto eol=lf
        *.cmd text eol=crlf
        *.bat text eol=crlf
        *.png binary
        *.jpg binary
        *.jpeg binary
        *.gif binary
        *.webp binary
        *.ico binary
        *.pdf binary
        *.zip binary
        *.gz binary
        packages.lock.json text eol=lf merge=binary
        packages.*.lock.json text eol=lf merge=binary
        """;

    private const string GitattributesShell = Gitattributes + "\n" + """
        *.sh text eol=lf
        *.bash text eol=lf
        *.bats text eol=lf
        """;

    private const string Editorconfig = """
        root = true

        [*]
        charset = utf-8
        end_of_line = lf
        insert_final_newline = true
        trim_trailing_whitespace = true
        indent_style = space
        indent_size = 4

        [*.{json,yml,yaml}]
        indent_size = 2

        [*.md]
        trim_trailing_whitespace = false

        [{Makefile,*.mk}]
        indent_style = tab
        """;

    private const string Gitignore = """
        .env
        .env.*
        !.env.example
        *.log
        *.tmp
        *.swp
        .DS_Store
        Thumbs.db
        .idea/
        .vs/
        """;

    private const string GitignoreDotnet = Gitignore + "\n" + """
        [Bb]in/
        [Oo]bj/
        TestResults/
        *.user
        *.suo
        *.nupkg
        *.snupkg
        .worktrees/
        .tmp/
        """;

    private const string GitignoreNix = Gitignore + "\n" + """
        result
        result-*
        """;

    private const string Readme = """
        # @@repositoryName@@

        Describe what this repository is for.

        ## Getting started

        Describe how to build, test, and run it.

        ## Contributing

        Changes land through pull requests against `@@defaultBranch@@`.
        """;

    private const string PullRequestTemplate = """
        ## Summary

        What changes and why.

        ## Linked issue

        Closes #

        ## Checks

        - [ ] Tests added or updated
        - [ ] Documentation updated
        """;

    private const string IssueFormBug = """
        name: Bug report
        description: Report something that does not work as expected
        body:
          - type: textarea
            id: what-happened
            attributes:
              label: What happened?
              description: Include what you expected instead.
            validations:
              required: true
          - type: textarea
            id: reproduce
            attributes:
              label: Steps to reproduce
            validations:
              required: true
        """;

    private const string IssueFormFeature = """
        name: Feature request
        description: Propose a change or addition
        body:
          - type: textarea
            id: problem
            attributes:
              label: Problem
              description: What cannot be done today?
            validations:
              required: true
          - type: textarea
            id: proposal
            attributes:
              label: Proposal
        """;

    private const string IssueFormAgentTask = """
        name: Task for a coding agent
        description: Describe work that a coding agent can do without asking back
        body:
          - type: markdown
            attributes:
              value: |
                An agent starts when the issue has the label `agent: ready`. Add it once the text is complete.
          - type: textarea
            id: goal
            attributes:
              label: Goal
              description: What should be different afterwards, and why?
            validations:
              required: true
          - type: textarea
            id: acceptance-criteria
            attributes:
              label: Acceptance criteria
              description: One checkbox for each result that a test can check.
              value: "- [ ] "
            validations:
              required: true
          - type: textarea
            id: context
            attributes:
              label: Context
              description: Files, examples, or limits that help.
        """;

    private const string HookPreCommitDiffCheck = """
        #!/bin/sh
        # Rejects staged whitespace errors.
        exec git diff --cached --check
        """;

    private const string HookPrePushDiffCheck = """
        #!/bin/sh
        set -eu

        # Check pushed tips from the worktree with a clean Git environment.
        for variable in $(env | sed -n 's/^\(GIT_[A-Za-z0-9_]*\)=.*/\1/p'); do
            unset "$variable"
        done

        while read -r _local_ref local_oid _remote_ref _remote_oid; do
            case "$local_oid" in
                *[!0]*) git show --format= --check --end-of-options "$local_oid" -- ;;
            esac
        done
        """;

    private const string HookCommitMessage = """
        #!/bin/sh
        exec dotnet tool run ci -- verify-commit-message --file "$1"
        """;

    private static readonly Dictionary<string, string> Content = new(StringComparer.Ordinal)
    {
        [BaselineMsBuildFolder.PropsProfile] = BaselineMsBuildFolder.EntryFile(BaselineMsBuildFolder.PropsName),
        [BaselineMsBuildFolder.TargetsProfile] = BaselineMsBuildFolder.EntryFile(BaselineMsBuildFolder.TargetsName),
        [BaselineTestProfiles.PropsProfile] = BaselineTestProfiles.Props,
        [BaselineTestProfiles.ConfigurationProfile] = BaselineTestProfiles.Configuration,
        ["gitattributes"] = Gitattributes,
        ["gitattributes-shell"] = GitattributesShell,
        ["editorconfig"] = Editorconfig,
        ["gitignore"] = Gitignore,
        ["gitignore-dotnet"] = GitignoreDotnet,
        ["gitignore-nix"] = GitignoreNix,
        ["readme"] = Readme,
        ["pull-request-template"] = PullRequestTemplate,
        ["issue-form-bug"] = IssueFormBug,
        ["issue-form-feature"] = IssueFormFeature,
        ["issue-form-agent-task"] = IssueFormAgentTask,
        ["issue-form-agent-task-forgejo"] = IssueFormAgentTask.Replace("\ndescription:", "\nabout:", StringComparison.Ordinal),
        ["issue-form-bug-forgejo"] = IssueFormBug.Replace("\ndescription:", "\nabout:", StringComparison.Ordinal),
        ["issue-form-feature-forgejo"] = IssueFormFeature.Replace("\ndescription:", "\nabout:", StringComparison.Ordinal),
        ["pre-commit-diff-check"] = HookPreCommitDiffCheck,
        ["pre-push-diff-check"] = HookPrePushDiffCheck,
        ["commit-msg-conventional"] = HookCommitMessage,
        ["sdk-bootstrap"] = SdkBootstrapProfiles.Shell,
        ["sdk-bootstrap-powershell"] = SdkBootstrapProfiles.PowerShell,
        ["tool-bootstrap"] = ToolBootstrapProfile.Shell,
    };

    /// <summary>Gets the profile IDs.</summary>
    public static IEnumerable<string> Ids => Content.Keys;

    /// <summary>Looks up the content of the profile named <paramref name="id"/>.</summary>
    public static bool TryGet(string id, out string content) => Content.TryGetValue(id, out content!);
}
