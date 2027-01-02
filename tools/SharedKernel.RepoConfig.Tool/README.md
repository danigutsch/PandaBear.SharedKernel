# SharedKernel repository configuration tool

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

`dotnet repo` maintains repository roadmap configuration, its optional GitHub projection, dependency
snapshots, and repository checks. It is a command-line wrapper over generic engines: the forge-neutral
`PandaBear.SharedKernel.Repositories` library, its GitHub provider `PandaBear.SharedKernel.Repositories.GitHub`, its
Forgejo provider `PandaBear.SharedKernel.Repositories.Forgejo` for label sync, and `PandaBear.SharedKernel.DevContainers`
for the dev container and Podman checks. The consuming repository owns its policy and data, such as the license
exceptions and documentation link scope in `.config/sharedkernel-repo.json`, its workflows, and protected-environment
approvals.

## Prerequisites

The tool targets the repository's .NET version (`RepositoryTargetFramework`) and rolls forward to a later major runtime when that one is not installed.
`verify-text-encoding`, `verify-line-endings`, `verify-json`, `verify-references`, `verify-gherkin`, `verify-target-frameworks`, `verify-msbuild-overrides`,
`dependency snapshot`, `dependency verify-license-exceptions`, and the `automation` steps also need Git on an absolute
`PATH` entry.
`verify-devcontainer` needs Docker on an absolute `PATH` entry, a container image with `bash`, and, without
`--devcontainer-cli`, a Linux x64 host with HTTPS access to `nodejs.org` and `registry.npmjs.org`.

## Installation

Install a validated candidate as a local tool from the feed that holds it, such as the folder that
`dotnet ci stage-candidate` stages a candidate in. Add the feed to `NuGet.Config` and map
`PandaBear.SharedKernel.*` to it. Map every other package, for example `*`, to the existing source, because
a package without a mapping does not restore once source mapping is enabled. With the SDK pinned in
`global.json`, `dotnet tool install` rejects `--add-source` when package source mapping is enabled.

```text
dotnet tool install PandaBear.SharedKernel.RepoConfig.Tool --version <validated-candidate-version>
dotnet tool run repo -- <command>
```

.NET tools run in full trust. Install only from trusted manifests and package sources.

Package ID: `PandaBear.SharedKernel.RepoConfig.Tool`. C# namespace: `SharedKernel.RepoConfig.Tool`.
Assembly/project identity: `SharedKernel.RepoConfig.Tool`. Source is public; registry publication remains
deferred, and nothing here implies availability on nuget.org.

## Usage

```bash
dotnet repo init
dotnet repo verify --root path/to/repository
dotnet repo set github.repository owner/repository
dotnet repo get next-work --limit 5
dotnet repo get by-label "area: tooling"
dotnet repo github reconcile
dotnet repo github reconcile --force
dotnet repo github link-subissue --repository owner/repository --parent 10 --child 20
dotnet repo github link-subissue --repository owner/repository --parent 10 --child 20 --force
dotnet repo github verify-environment-protection --repository owner/repository --environment production
dotnet repo github sync-settings --repository owner/repository
dotnet repo github sync-settings --repository owner/repository --force
dotnet repo github sync-labels --repository owner/repository --forge github
dotnet repo github sync-labels --repository owner/repository --forge github --force
dotnet repo github sync-labels --repository owner/repository --forge https://codeberg.org --force
dotnet repo verify-closing-issue --forge https://codeberg.org --repository owner/repository --pull-request 12 --head 0123456789abcdef0123456789abcdef01234567
dotnet repo baseline verify
dotnet repo baseline apply
dotnet repo baseline apply --force
dotnet repo new --root ./example-repo --language dotnet
dotnet repo new --root ./example-repo --language dotnet --feature readme --feature signed-commits --force
dotnet repo automation publish-result --force
dotnet repo verify-podman-dns --verbosity quiet
dotnet repo run-isolated-podman --image-store /absolute/path/to/overlay/store \
    --network-helper slirp4netns -- dotnet test --project tests/Example.Tests
dotnet repo verify-json
dotnet repo verify-line-endings
dotnet repo verify-links
dotnet repo verify-links roadmap/README.md
dotnet repo verify-references
dotnet repo verify-gherkin
dotnet repo verify-gherkin tests/Features/booking.feature tests/Features/Tours
dotnet repo verify-action-pins
dotnet repo verify-action-pins --manifest .github/action-pins.json
dotnet repo verify-dependabot
dotnet repo verify-target-frameworks
dotnet repo verify-target-frameworks --root path/to/repository
dotnet repo verify-msbuild-overrides
dotnet repo dependency submit --snapshot TestResults/dependency-snapshot.json --repository owner/repository
dotnet repo dependency verify-license-exceptions --github-output "$GITHUB_OUTPUT"
dotnet repo verify-devcontainer --exec "dotnet --version" --exec "git --version"
```

| Command | Purpose |
| --- | --- |
| `init` | Creates missing roadmap structure files and keeps existing ones. GitHub integration starts disabled. |
| `verify`, `diff` | Verify the roadmap structure, configuration, and items; `diff` reports failures as drift. |
| `set <key> <value>` | Sets `github.repository`. |
| `get <query> [<value>]` | Lists roadmap items for `next-priority`, `next-unblocked`, `next-work`, `next-blockers`, `next-enablers`, `low-hanging-fruit`, `pareto`, `blocking-overview`, `blockers-of <item-id>`, `by-tag <tag>`, or `by-label <label>`, and counts for `tags` or `labels`. `--type` filters by roadmap type; `--limit` caps the list at 10 by default. |
| `github sync` | Projects roadmap items to GitHub issues and Projects. |
| `github reconcile` | Reconciles the GitHub snapshot and resolves transferred issue identities. |
| `github import` | Imports the reconciled issue snapshot into roadmap items. |
| `github link-subissue` | Previews or creates a native GitHub parent/subissue link between existing issues in the same repository. |
| `github verify-environment-protection` | Reads the exact environment and verifies that it requires a reviewer and disables administrator bypass. |
| `github sync-settings` | Sets how a GitHub repository merges and what its default branch requires; see [Branch protection](#branch-protection). |
| `github sync-labels` | Creates the configured labels that are missing and updates those that differ, on the forge that `--forge` names: `github` or the address of a Forgejo instance; see [Repository labels](#repository-labels). |
| `baseline verify` | Fails when a managed baseline file is missing, outdated, edited by hand, or unmanaged; see [Repository baseline](#repository-baseline). |
| `baseline apply` | Creates and updates the managed baseline files; previews unless `--force` is given. |
| `new` | Starts a repository from a language and features: writes the baseline files and their configuration and initializes Git; previews unless `--force` is given. See [Starting a repository](#starting-a-repository). |
| `seed-drift` | Compares selected write-once files with the current catalog. See [Comparing write-once files](#comparing-write-once-files). |
| `check-tracked` | Runs configured check lanes against nonempty Git-index selections. See [Repository checks](#repository-checks). |
| `verify-commit-signatures --base <ref> --head <ref>` | Verifies the submitted commits with the protected base's SSH signers. See [Verifying signed commits](#verifying-signed-commits). |
| `signing sign-head`, `signing sign-branch` | Sign the commits of an agent with your own key; preview unless `--force` is given. See [Signing the commits of an agent](#signing-the-commits-of-an-agent). |
| `signing create-key`, `signing verify-key`, `signing import-web-flow-key` | Create an SSH signing key for an agent, check that a GitHub account lists it, and import the keys that GitHub signs website commits with. See [Managing signing keys](#managing-signing-keys). |
| `verify-retired-signer --allowed-signers <path> --public-key <path>` | With `--lost-before <yyyyMMdd>` or `--compromised`, verifies that a retired SSH signing key is no longer trusted. See [Verifying a retired signing key](#verifying-a-retired-signing-key). |
| `verify-signer-labels --file <path> --pattern <pattern>` | Verifies that the key comments of an allowed signers file follow a naming pattern. See [Verifying signer labels](#verifying-signer-labels). |
| `verify-closing-issue --forge <url> --repository <owner>/<name> --pull-request <number> --head <sha>` | Verifies that a pull request names an open issue that merging it closes. See [Requiring a closing issue](#requiring-a-closing-issue). |
| `verify-publication` | Checks a staged policy, Git paths, and index blobs before publication. See [Publication guard](#publication-guard). |
| `automation <step>` | Runs the integrity-bound GitHub Actions steps `plan-github`, `validate-plan`, `apply-plan`, `seal-result`, `verify-result`, and `publish-result`. `publish-result --force` opens the sealed result as a draft pull request; see [Roadmap publication](#roadmap-publication). |
| `verify-text-encoding` | Fails when a text blob in the Git index is not valid UTF-8 or contains NUL. |
| `verify-podman-dns` | Checks local rootless Podman aardvark-dns state without changing it. |
| `run-isolated-podman` | Runs a trusted test command with private local rootless Podman storage and networking. |
| `run-with-budget` | Runs one trusted Linux command while its caller-supplied resource floors hold. |
| `verify-json` | Fails when the working-tree content of a `*.json` file in the Git index is missing, not UTF-8, or not JSON. Comments, trailing commas, and a UTF-8 byte order mark are allowed. Each failure names the path, line, and byte. |
| `verify-line-endings` | Fails when a file in the Git index has CRLF or mixed line endings, staged or in the working tree, while its attributes set `eol=lf`, or LF or mixed line endings in the working tree while they set `eol=crlf`. |
| `verify-links [<path>...]` | Fails on a broken local link or Markdown anchor, a link that leaves the repository, an issue or pull request reference in documentation files, or a path or pattern that selects no file; see [Documentation links](#documentation-links). |
| `verify-references` | Fails on an issue or pull request reference in a tracked text file; see [Issue and pull request references](#issue-and-pull-request-references). |
| `verify-gherkin [<path>...]` | Checks tracked Gherkin feature files against the configured rules; see [Gherkin feature files](#gherkin-feature-files). |
| `verify-action-pins [--manifest <path>]` | Checks every action that the workflow files directly in `.github/workflows` and the `action.yml` and `action.yaml` files under `.github/actions` use. Fails when an external `uses:` reference is not pinned to a full 40-character commit SHA, is absent from the manifest (default `.github/action-pins.json`), pins another SHA than the manifest, or lacks the manifest version as its trailing comment on the same line; `docker://` step references always fail. A local step reference must name a directory under `./.github/actions/` whose action file was read, or lie below a directory that the manifest lists in `checkoutPaths` and that an earlier `actions/checkout` step of the same job names as its `with.path`, under the conditions in [reusable workflows](../../docs/ci/reusable-workflows.md#pinned-third-party-actions) (the repository and revision of that checkout are not checked); a local job reference must name a workflow file that was read. A Docker action must name its image as `docker://<registry>/<name>:<tag>@sha256:<64 hex>`; a `Dockerfile` fails. A file that is not valid YAML, is a link, or exceeds 1 MiB fails, and a root without `.github/workflows` is an error. The files are read as YAML by the engine of [`ci verify-workflows`](../SharedKernel.CI.Tool/README.md#verify-job-image-and-action-pins), which checks the job images of the same files and the actions under `.forgejo` and `.gitea`. `firstParty` repositories need only the full SHA. See [reusable workflows](../../docs/ci/reusable-workflows.md#pinned-third-party-actions). |
| `verify-dependabot` | Fails when an `ignore` entry in `.github/dependabot.yml` has no `update-types`. GitHub applies such an entry to security updates as well, so the dependency would never receive a security pull request; list the `version-update:semver-*` types instead. The check is line based and expects block-style YAML. |
| `verify-target-frameworks` | Checks the target frameworks, roll-forward, lock files, pinned SDK, and `dotnet run --project` lines of the tracked project files against the configured policy; see [Target frameworks](#target-frameworks). |
| `verify-msbuild-overrides` | Fails when a tracked MSBuild file sets a package version outside `Directory.Packages.props` or suppresses warnings with `NoWarn` without explaining why; see [MSBuild overrides](#msbuild-overrides). |
| `verify-test-taxonomy` | Checks declared production and test ownership, test types, project names, and seam registers; see [Test taxonomy](#test-taxonomy). |
| `dependency snapshot` | Generates a dependency snapshot from committed lock files; see [Offline dependency snapshots](#offline-dependency-snapshots). |
| `dependency trial-upgrade` | Tests a NuGet version set in a disposable checkout and writes review artifacts. See [NuGet upgrade trials](#nuget-upgrade-trials). |
| `dependency compare-restore` | Compares restored versions, classifications, dependencies, and selected assets across two checkouts. |
| `dependency inspect-pin` | Reports resolved package ownership and the SDK dependency paths for one package. |
| `dependency submit` | Submits a dependency snapshot to the GitHub dependency graph. |
| `dependency verify-license-exceptions` | Verifies the configured license exceptions; see [License exceptions](#license-exceptions). |
| `verify-devcontainer` | Starts the dev container of the root, runs each `--exec` command in it, and removes it; see [Dev container validation](#dev-container-validation). |

`github` commands other than the read-only `verify-environment-protection`, `baseline apply`,
`automation publish-result`, `dependency submit`, `signing sign-head`, `signing sign-branch`, and
`signing import-web-flow-key` preview their changes unless `--force` is given. Lines that describe previewed changes start with `preview:`. The `publish-result`
preview names the repository, base SHA, branch, and changed paths; the `dependency submit` preview names
the snapshot, its size, and the endpoint. Every command except `verify-podman-dns`, `run-isolated-podman`,
`run-with-budget`, `verify-closing-issue`, `github link-subissue`, `github verify-environment-protection`, `signing create-key`,
`signing verify-key`, and `signing import-web-flow-key` takes `--root <path>`,
which defaults to the current directory. A relative root resolves from the current directory, an empty value is a command-line error, and a root that is not an existing directory fails with `--root is not an existing directory: <path>`;
only `init` and `new` accept a root that does not exist yet, which they create. Relative `--snapshot`, `--github-output`, `--log-directory`,
`--devcontainer-cli`, and `verify-links` paths resolve against it. Run `dotnet repo <command> --help` for the
options of each command. `--repository` takes two parts of ASCII letters, digits, `-`, `.`, and `_`, neither of which is `.` or `..`; anything else is a
command-line error. The GitHub commands then also apply GitHub's narrower owner and name rules.

`[diagram]` before a command line prints how the tool parses it without running it, and exits 1 when the
command line does not parse, as in `dotnet repo [diagram] verify-json --root .`.

## Configuration

Commands that apply consumer policy read `.config/sharedkernel-repo.json` under `--root`. The file is
strict JSON of at most 1 MiB with `"version": 1`: property names are camelCase and match exactly, and
comments, trailing commas, and unknown or repeated properties are errors. Paths in it are relative to the
root, use `/`, and have no empty, `.`, or `..` segments; symbolic links are not followed. Errors name the
file and the JSON path of the problem. A command fails when the file lacks its section.

```json
{
  "version": 1,
  "labels": [
    { "name": "type: feature", "color": "a2eeef", "description": "New capability" }
  ],
  "licenseExceptions": {
    "approval": {
      "file": ".config/sharedkernel-candidate.json",
      "values": {
        "packageVersion": "1.0.0-alpha.1",
        "libraryRevision": "0123456789abcdef0123456789abcdef01234567",
        "libraryDirty": false
      }
    },
    "packages": {
      "Example.Package": "2.0.0"
    }
  },
  "links": {
    "include": ["README.md", "docs/*.md"],
    "exclude": ["*/bin/*", "docs/GENERATED*.md"]
  },
  "baseline": {
    "repositoryName": "example",
    "defaultBranch": "main",
    "files": [
      { "path": ".gitattributes", "profile": "gitattributes" },
      { "path": "CODEOWNERS", "source": ".config/baseline/CODEOWNERS" }
    ],
    "gitConfig": [
      { "key": "pull.ff", "value": "only" }
    ],
    "hooks": {
      "directory": ".githooks",
      "hooks": [ { "name": "pre-commit", "profile": "pre-commit-diff-check" } ]
    }
  }
}
```

### License exceptions

`dependency verify-license-exceptions` checks the `licenseExceptions` section, which records package
license exceptions that a review approved:

- Each property in `approval.values` must hold the same string or boolean at the top level of the JSON file
  that `approval.file` names. A change to any approved value, such as a new pinned version, needs a new
  review.
- Each package in `packages` must resolve to its approved version in every target of every
  `packages.lock.json` in the Git index, and at least one of them must resolve it. Package IDs ignore case;
  versions match exactly.

Every finding is listed. When none is found, `--github-output <path>` appends
`packages=pkg:nuget/<id>@<version>,...` in the configured order, the format of the
`allow-dependencies-licenses` input of GitHub's dependency review action; a failure appends nothing.

### Lock-exempt projects

`lockExemptProjects` lists solution projects, as repository-relative project file paths with `/` separators, that keep no
`packages.lock.json`, for example `"lockExemptProjects": ["src/Library/Library.csproj"]`. `dependency snapshot` then needs no lock
for them and writes no manifest for them. A solution project that is not listed must still have a committed lock file, so a
repository that locks every project needs no entry. An entry fails the snapshot when it is not a project of the solution
or when its lock file is committed. List a project only when every package it resolves also appears in the lock file of another retained
project (retain as few locks as that allows); otherwise the snapshot would omit that package. Set `RestorePackagesWithLockFile` to `false` in the listed project
files, because NuGet reports NU1005 for a lock file next to a project with the property false.

`dotnet release verify-lock-coverage` of the versioning tool verifies these rules for every project file under the root, not only
those under `src`, and a consumer repository runs it in its own CI after restoring the solution (see its
[README](../SharedKernel.Versioning.Tool/README.md#checks)). Two optional properties tune it. `lockRetentionScope` is an array of
path patterns, such as `["src/*"]`; only retained libraries that match one must lock a package that no other lock file covers, and
every non-executable project is checked when it is absent. `lockRuntimeIdentifiers` is an array of
`{ "project": "src/Bundle/Bundle.csproj", "runtimeIdentifiers": ["linux-x64"] }`; each locked project in the closure of that
project, through its `ProjectReference` items, must keep a lock file target for each runtime identifier, as a self-contained
bundle that restores in locked mode requires.

### Documentation links

`verify-links` checks the documentation files that the `links` section selects:

- `include` holds at least one path pattern. Without arguments, the command scans each file whose path matches one.
- `exclude` holds path patterns of files that are never scanned, matched after symbolic links resolve; it may be
  empty.
- Patterns match the whole root-relative path with
  `FileSystemName.MatchesSimpleExpression(pattern, path, ignoreCase: false)`: `*` matches any characters, including
  `/`, and `?` matches one character.

Paths given as arguments replace `include` but not `exclude`. Each names a `.md` or `.txt` file, or a directory whose
`*.md` files are scanned recursively, relative to the root. Files resolve through symbolic links, and a file that
resolves outside the root is skipped. The walk does not descend into symbolic links to directories.

A path that names no such file, and an `include` pattern that matches no file, fail the check, so a typing error or a
moved folder cannot pass unnoticed. Files that only `exclude` removes do not count as missing.

Outside fenced code (lines that start with three backticks or tildes), every line, including inline code and HTML
comments, is checked:

- Inline links end at the first `)`; reference definitions and autolinks that hold `://` or start with `#` are
  checked too (the forms follow the list). URLs and `mailto:`, `tel:`, and `urn:` targets are not followed.
- A local target is percent-decoded, resolves against the file's directory through symbolic links, and must exist
  inside the root. A target that starts with `/` resolves from the file system root, so it leaves the repository.
- A fragment in a link to a Markdown file must name a heading anchor of that file, ignoring case. Every line that
  starts with `#` is a heading. Its anchor is the one GitHub generates, as
  [github-slugger](https://github.com/Flet/github-slugger) reproduces it: the lowercased heading keeps letters of any
  script, marks, decimal and letter numbers, connector punctuation such as `_`, spaces, and `-`, and turns each space
  into `-`, so `ASP.NET Core` becomes `aspnet-core` and a leading emoji leaves a leading `-`. HTML tags are dropped, and
  so are underscores that delimit emphasis outside code spans. A repeated anchor gets the suffix `-1`, `-2`, and so on.
- Issue and pull request references are findings, as `verify-references` defines them; see
  [Issue and pull request references](#issue-and-pull-request-references). A local fragment that starts with a
  number, such as the anchor of a heading `4. Merge`, reads as a bare reference, so start such a heading with a
  word, as in `Step 4: Merge`.

The link forms, as a documentation line would hold them:

```text
[text](target)
[name]: target
<target>
```

Lines, whitespace, lowercasing, and percent-decoding follow Python's string rules, so a UTF-8 byte order mark stays
part of the first line. Each finding names the root-relative path and line of the resolved file; a file that cannot be
read or is not UTF-8 is a finding. On success the command prints how many files it scanned.

### Issue and pull request references

`verify-references` checks the working-tree content of the tracked text files that the `references` section
selects, so that no file of the repository cites an issue or pull request; state the durable fact instead. Both
properties are required:

```json
{
  "version": 1,
  "references": {
    "include": ["*"],
    "exclude": [
      { "path": "roadmap/items/*.json", "reason": "Roadmap items map to GitHub issues for the roadmap sync." },
      { "path": "src/*/wwwroot/lib/*", "reason": "Vendored third-party files keep their upstream text." }
    ]
  }
}
```

`include` holds at least one path pattern of the files to scan. Each `exclude` entry names a path pattern of
included files that are not scanned and the one-line `reason` why they may hold references: files whose content is
the input or output of a feature that reads or writes issue references, and vendored files. Keep each pattern as
narrow as the reason allows. In a pattern `*` matches any characters, `/` included, and `?` matches one. An entry
that matches no scanned file is a finding, so exclusions do not outlive the files they cover. There is no inline
suppression.

A file is text unless Git sees binary content in the index or the working tree, or its `text` attribute is unset,
as the `binary` macro unsets it. Symbolic links, submodules, untracked files, and files missing from the working
tree are skipped. Every line counts, including code, comments, strings, and fenced code in Markdown. These are
findings:

```text
https://github.com/owner/name/issues/123
https://gitlab.com/group/name/-/merge_requests/123
https://codeberg.org/owner/name/pulls/123
issues/123  pull/123
#123  GH-123  PR-123  issue-123  owner/name#123  name#123
issue 123  pull request 123  merge request 123  epic 123  PR 123  MR 123
```

An issue, pull request, or merge request URL is one whose path holds an `issues`, `pull`, `pulls`,
`merge_requests`, or `pull-requests` segment followed by a number. A repository name before `#` needs a number of
two or more digits, because a single digit, as in `key#2`, is a suffix. Values that only look like references are
not findings:

- other URLs and their fragments;
- hexadecimal colors after `fill`, `stroke`, `color`, `background`, or `border` and a `:` or `=`, in the arguments
  of a CSS color function such as `light-dark(#ffffff, #111827)` or `var(--text, #111)`, and in any declaration
  of a `.css`, `.less`, `.sass`, or `.scss` file;
- a string literal or code span that holds only the number, as in `"#2"`, `` `#2` ``, `<c>#2</c>`, or
  `"#000000"`;
- character references such as `&#60;` and Mermaid's `List#60;T#62;`;
- standard names such as `Unicode Standard Annex #15`, `UAX #15`, `UTS #39`, `UTR #36`, `PKCS#12`, and `C#12`;
- path segments such as `items/#0/name`, file names such as `photo #1.jpg`, and keys such as `"#1":`;
- C# preprocessor directives, shell, YAML, and `.editorconfig` comments, and shebangs, because `#` there is
  followed by a letter or a space.

Findings name the path and line. A file that cannot be read, is larger than 64 MiB, or is not UTF-8 is a finding.
On success the command prints how many files it scanned.

### Gherkin feature files

`verify-gherkin` checks the working-tree content of the `*.feature` files in the Git index against the
`gherkin` section, whose properties are all required:

```json
{
  "version": 1,
  "gherkin": {
    "include": ["tests/*"],
    "exclude": ["tests/Generated/*"],
    "allowedTagPatterns": ["@smoke", "@wip", "@ADR:\\d+", "@BC:.+"],
    "forbiddenTags": ["@skip"],
    "featureNameMaxLength": 250,
    "scenarioNameMaxLength": 150
  }
}
```

- Without arguments, the command checks the tracked feature files that an `include` pattern matches. Paths on
  the command line, relative to the root and separated by `/`, replace `include`: each names a tracked feature
  file or a directory that holds one, or the command fails. `exclude` patterns leave files out in both cases.
  Patterns match the whole path case-sensitively, and `*` also matches `/`.
- Each tag must match an `allowedTagPatterns` entry as a whole: the pattern `p` compiles as `\A(?:p)\z` with
  `RegexOptions.NonBacktracking`. A tag in `forbiddenTags` is also reported.
- Name lengths count Unicode code points.

Each finding names the path and line:

- An empty file, or a file that does not end with a newline.
- Trailing whitespace on any line, and a tab on a line that is neither blank nor a comment.
- A tag that is not allowed or is forbidden. Tags are the whitespace-separated words that start with `@` on a line
  that starts with `@`.
- A `Feature:` without a name or with a longer name, a file without a named `Feature:`, and a Feature name that an
  earlier checked file has. Files are checked in ordinal path order.
- A `Scenario:` or `Scenario Outline:` without a name, with a longer name, or with the name of an earlier scenario
  in the file.
- A `Scenario Outline:` without an `Examples:` before the next scenario or the end of the file, reported at that
  line.
- A file without a scenario.

Lines end at LF, CRLF, or CR. A line whose first non-blank character is `#` is a comment, and the text from the
first `#` in any other line is ignored, also inside a name. A keyword counts only at the start of a line and directly
before a colon, or alone, which leaves its name empty. `Example:`, `Scenario Template:`, and `Scenarios:` are not
keywords, so a file whose scenarios all use `Example:` has no scenario. A UTF-8 byte order mark stays part of the
first line, which is then neither a keyword, a tag, nor a comment.

### Test taxonomy

`repo verify-test-taxonomy --root .` validates the tracked `.config/test-taxonomy.json`. The version
1 inventory contains these lists.

| Field | Contents |
| --- | --- |
| `sutRoots`, `testRoots` | Separate root-relative directories containing production projects and test projects. |
| `suts` | Each tracked production project `path`, its `directOwner`, and the `requiredTypes` the inventory expects it to retain. |
| `suites` | Each runnable test project `path`, its tracked Markdown `register`, and its `seams`. |
| `supportProjects` | Paths of test-only helpers, hosts, and contracts that do not themselves run tests. |

Each seam declares a registered `sut`, its `type`, the `dependency` boundary, one or more `capabilities`, and its
CI `lane`. Allowed types are `Unit`, `Component`, `Api`, `Contract`, `Integration`, `System`, `Architecture`,
and `Performance`. Inventory paths use `/` separators.

The declared seams give a suite its name. A suite is named `<SUT>.Tests.<Type>`, with the SUT and the type of its
seam. A suite with several seams states in `sharedExecutableReason` why they belong in one executable and takes the SUT
of its first seam: `<SUT>.Tests.<Type>` when every seam has the same type, and `<SUT>.Tests` otherwise. A suite with
one seam has no `sharedExecutableReason`. An unknown property is an error.

```json
{
  "path": "tests/Widget.Tests/Widget.Tests.csproj",
  "register": "tests/README.md",
  "sharedExecutableReason": "The browser tests lay out the pages that the in-process tests render.",
  "seams": [
    { "sut": "src/Widget/Widget.csproj", "type": "Unit", "dependency": "in-process", "capabilities": ["rendering"], "lane": "browser" },
    { "sut": "src/Widget/Widget.csproj", "type": "System", "dependency": "playwright", "capabilities": ["layout"], "lane": "browser" }
  ]
}
```

The command checks the Git index against the declared project paths, using the working copy for inventory content.
Stage new files before verification. With `--report` the command prints its findings and exits 0. Invalid or
unreadable inventory files and Git failures still return an error.

To include live GitHub Project metadata, pass `--github-project`. This mode reads
`.config/test-taxonomy-project.json` under the same repository root. Supply the
exact Project node ID, owner login and Project number, the required field names and
types, and the explicit repository-qualified issues to verify.

```json
{
  "version": 1,
  "target": { "id": "project-node-id", "owner": "example-owner", "number": 1 },
  "fields": [{ "name": "Coverage owner", "type": "TEXT" }],
  "issues": [{ "repository": "example-owner/example-repository", "number": 27 }]
}
```

The supported types are `TEXT`, `NUMBER`, and `SINGLE_SELECT`. A required issue must
be a Project member and have exactly one value of each required type. Text must
be non-blank. A selection must refer to a current field option. The repository
owns the applicable issues, field choices, and any further value or exception policy.

Use an authorized GitHub credential with Project and issue read access. The
command reads `GH_TOKEN`, then `GITHUB_TOKEN`. A local authenticated gh session
can supply it through `GH_TOKEN="$(gh auth token)" dotnet repo verify-test-taxonomy --github-project`.
The Project check sends only GraphQL queries. Findings remain advisory with
`--report`. Invalid policy, inaccessible metadata, and unusable membership
pagination still return an error. Membership reads stop at 1,000 pages, leaving
room for partially filled pages within GitHub's 50,000-item Project limit.
[GitHub Project limits](https://docs.github.com/en/issues/planning-and-tracking-with-projects/managing-items-in-your-project/adding-items-to-your-project).

### Target frameworks

`verify-target-frameworks` audits the target frameworks of the tracked `*.csproj`, `*.fsproj`, and `*.vbproj` files
against the `targetFrameworks` section without building anything, so that a framework change is an edit of the
policy, a run of the check, and the fixes it reports:

```json
{
  "version": 1,
  "targetFrameworks": {
    "projects": [
      { "include": "src/*.Analyzers/*.csproj", "frameworks": ["netstandard2.0"] },
      { "include": "tools/*.csproj", "frameworks": ["net10.0"], "rollForward": "Major" },
      { "include": "*.csproj", "frameworks": ["net10.0", "net11.0"] }
    ],
    "commandFiles": [".github/*", "*.sh", "*.md"]
  }
}
```

- `projects` is a nonempty list of rules. The first rule whose `include` pattern matches a project applies to it;
  patterns match the whole path case-sensitively, and `*` also matches `/`. `frameworks` is a nonempty list of
  distinct target framework monikers such as `net10.0`, `netstandard2.0`, or `net10.0-windows`. `rollForward` is
  optional: `Minor`, `Major`, `LatestPatch`, `LatestMinor`, `LatestMajor`, or `Disable`, in any case.
- `commandFiles` is an optional list of path patterns of tracked files whose `dotnet run` lines are checked.
- `frameworkProperties` is an optional repository-relative path of an MSBuild file that defines framework properties.
  A rule's `frameworks` entry may then be `$(Name)`, which stands for the `;`-separated list that the property holds
  in that file, evaluated as described below. A reference needs `frameworkProperties`, and a property that the file
  does not define is reported against the policy file, naming the rule. A referenced list must be unique and
  ascending by version, or the file is reported. With `frameworkProperties` set, the check also scans the tracked
  `*.csproj`, `*.fsproj`, `*.vbproj`, `*.props`, `*.targets`, `*.nuspec`, `.github/**/*.yml`, `.github/**/*.yaml`,
  `*.sh`, and `*.ps1` files and the policy file for .NET framework names, `net<major>.<minor>` with an optional
  `-platform` suffix such as `net11.0-windows`, and reports each with its line number. `netstandard` and `netcoreapp`
  names, the `frameworkProperties` file, and the right side of a `'$(TargetFramework)' == '…'` condition are not
  reported. Without `frameworkProperties`, no file is scanned and rules name frameworks literally.

Each finding names the project, lock file, `global.json`, or command file. Projects come first in ordinal path
order, then SDK findings, then command file findings. The command checks, for each project:

- A project that no rule includes is reported, and gets no other check.
- `TargetFramework` and `TargetFrameworks` as the evaluation below finds them. A non-empty `TargetFramework`
  together with a non-empty `TargetFrameworks` is reported, because the SDK cross-targets only when
  `TargetFramework` is empty, so the project builds only that one framework. The fix is to clear it with
  `<TargetFramework></TargetFramework>` where `TargetFrameworks` is set.
- The declared frameworks, which are the `TargetFrameworks` list or else `TargetFramework`, must be the rule's
  `frameworks`, in any order and ignoring case. A project that declares none is reported.
- When the rule sets `rollForward`, the final `RollForward` value must equal it ignoring case. An unset value is
  `Minor`.
- When `packages.lock.json` next to the project is tracked, the frameworks that its top-level `dependencies` keys
  name must be the frameworks that the project builds. A key loses a `/` runtime identifier suffix, and
  `.NETStandard,Version=v2.0`, `.NETCoreApp,Version=v10.0`, and `.NETFramework,Version=v4.8` become
  `netstandard2.0`, `net10.0`, and `net48`.
- When a tracked `global.json` at the root sets `sdk.version`, each framework of the form `netN.M` or `netcoreappN.M`
  with `N` of at least 5 whose major version is above that of the SDK is reported once, with the first project that
  builds it.
- In a tracked file that `commandFiles` selects, a line with `dotnet run` and `--project <path>` is reported when
  the path names a tracked project, or a directory that holds exactly one tracked project file, that builds more
  than one framework, and the line has no `-f` or `--framework`. A line that ends with `\`, or with a backtick
  after an odd number of backticks, continues on the next line. A path with `$`, `{`, `%`, or `<`, or that names
  no tracked project, is skipped.

The properties are read statically, like a local build with no global properties and no environment variables:

- The `Directory.Build.props` chain applies first: the nearest tracked file at or above the project directory, but not
  above `--root`. The project file body follows. For `RollForward` only, the `Directory.Build.targets` chain
  follows that.
- Only top-level `PropertyGroup` elements and `Import` elements are read, in document order. An `Import` whose
  `Project` calls `GetPathOfFileAbove` for the same file name continues with the nearest such file above the
  importing file's directory, at that point. An `Import` of `$(MSBuildThisFileDirectory)folder/*.props` or
  `*.targets` continues with each tracked file of that folder with that extension, in ordinal order of the names.
  Other imports are ignored.
- Property names are case-insensitive, and `$(Name)` becomes the current value or an empty string. Every property
  that is set by an applicable group is tracked, so a central `$(RepoFrameworks)` resolves.
- A `Condition` on a group, a property, or an import supports `'a' == 'b'` and `'a' != 'b'` terms joined by `and` and
  `or`, where `and` binds tighter, without parentheses, comparing ignoring case after substitution. Any other
  condition, such as `Exists(...)`, a property function, or an unquoted operand, skips the assignment. When that
  property is `TargetFramework`, `TargetFrameworks`, or `RollForward` (the last only when a rule checks it), the
  command reports it, and so for a value of those properties that still holds `$(`, `@(`, or `%(`. The project has
  no other findings then. An import with such a condition is followed.
- `Choose`, targets, item metadata, SDK-provided properties, and files outside the Git index are not read.

### MSBuild overrides

`verify-msbuild-overrides` reads the tracked `*.props`, `*.targets`, and `*proj` files without evaluating them and needs
no configuration. It reports, by file and line:

- a `VersionOverride` attribute or child element of a `PackageReference`;
- a `Version` attribute or child element of a `PackageReference` in a file whose directory, or a parent directory
  under the root, has a tracked `Directory.Packages.props`, so a project outside central package management keeps its
  versions;
- a `NoWarn` element, such as a `<NoWarn>` property or item metadata, or a `NoWarn` attribute, without an XML comment
  of at least 20 characters that ends on the line directly above it.

A package version outside `Directory.Packages.props` is an exception that the comment directly above its element
justifies. The comment starts with `version-override:` and gives a reason of at least 20 characters:

```xml
<!-- version-override: The packed generator must load in the oldest supported compiler. -->
<PackageReference Include="Microsoft.CodeAnalysis.CSharp" VersionOverride="4.8.0" />
```

Prefer a version in `Directory.Packages.props` that a project selects with a property, as a conditional
`PackageVersion` item does; items evaluate after every property, so the condition sees the properties of the project
([central package management](https://learn.microsoft.com/nuget/consume-packages/central-package-management),
[MSBuild evaluation](https://learn.microsoft.com/visualstudio/msbuild/build-process-overview#evaluation-phase)):

```xml
<PackageVersion Include="Example" Version="1.0.0" Condition="'$(UseExampleFloor)' == 'true'" />
<PackageVersion Include="Example" Version="1.2.0" Condition="'$(UseExampleFloor)' != 'true'" />
```

The check reads files statically: it does not follow imports, so a props file counts as under central package
management when a `Directory.Packages.props` is at or above its own directory.

### Analyzer policy

`verify-analyzer-policy` keeps the analyzer rules a repository protects enforced, and reads the `analyzerPolicy` section:

```json
"analyzerPolicy": {
  "protectedRules": ["SKASPNET002", "SKASPNET003"],
  "analyzerPackages": ["PandaBear.SharedKernel.AspNetCore.Analyzers"],
  "catalogs": [{ "fileName": "ServiceBoundaries.txt", "projects": ["src/*/*.csproj"] }],
  "exclude": [{ "path": "tests/*.cs", "reason": "The analyzer tests name the rules on purpose." }],
  "exceptions": [{ "rule": "SKASPNET003", "path": "samples/.editorconfig", "reason": "The samples show one service." }]
}
```

`protectedRules` names diagnostic IDs, or a prefix and `*` for every rule of a family, such as `SK*`.

Mark the rules `NotConfigurable` in their analyzer, as `SKASPNET002` and `SKASPNET003` are: the compiler then ignores
`NoWarn`, rule sets, `.editorconfig` and global config severity, and `#pragma warning disable` for them. The command
covers what the tag does not stop. It reads the tracked files without building and reports, by file and line:

- a `RunAnalyzers`, `RunAnalyzersDuringBuild` or `RunAnalyzersDuringLiveAnalysis` property that is not literally `true`;
- an `Analyzer Remove` that is a wildcard, an item list, or names an `analyzerPackages` package, a `PackageReference`
  to such a package that removes it, excludes `all`, `analyzers`, `build` or `buildTransitive` assets, or includes assets
  without `analyzers`;
- an `AdditionalFiles Remove` of a catalog or a wildcard, a catalog file that no tracked file provides, and a project
  matching `catalogs[].projects` that neither it nor a `Directory.Build.props` or `Directory.Build.targets` above it
  gives the catalog through an `AdditionalFiles` item;
- a `dotnet_diagnostic.<rule>.severity` of `none`, `silent` or `suggestion` for a protected rule in a tracked `.editorconfig` or
  global config file, unless `exceptions` names that rule and that file with a reason; an exception that no file needs is reported;
- a protected rule in `NoWarn` or `WarningsNotAsErrors`, or in a `#pragma warning disable`;
- a `generated_code = true` entry in a tracked `.editorconfig` or global config file;
- a tracked C# file that is named `.g.cs`, `.g.i.cs`, `.generated.cs` or `.designer.cs`, starts with an
  `<auto-generated>` comment, or carries a `GeneratedCode` or `CompilerGenerated` attribute, because analyzers skip
  generated code;
- a `SuppressMessage` attribute that names a protected rule, or whose check ID is neither a string literal nor a constant of
  `SharedKernel.CodeAnalysis.RuleIds`, which is named after the rule it holds;
- a type or `using` alias called `RuleIds`, which could give such a constant another value.

The compiler honours `SuppressMessage` even for a rule that is not configurable, which is why the command rejects it.
`exclude` lists tracked C# files that are not scanned; an entry that matches no file is reported. The check reads files
statically and does not evaluate MSBuild conditions, so a property that is conditionally `true` passes, and a literal in
a comment or string that looks like a `SuppressMessage` call is reported.

### Repository labels

`github sync-labels --repository owner/name` reads the `labels` section, a nonempty array of labels:

- `name` has 1 to 50 characters, without control characters or surrounding white space. Names must differ
  ignoring case, because GitHub matches label names ignoring case.
- `color` is six hexadecimal digits without `#`.
- `description` has at most 100 characters without control characters, and may be empty.

The command reads every page of the repository's labels from `https://api.github.com/repos/<owner>/<name>/labels`
and compares them with the configured labels. A missing label is created; a label whose name casing, color, or
description differs is updated. Colors compare ignoring case, and a label without a description matches an
empty `description`. Labels that are not configured are never deleted. Without `--force`, the command prints a
`preview:` line for each label it would create or update and a summary, and writes nothing. With `--force`, it
writes each change and prints the same summary.

Both modes read `GH_TOKEN`, then `GITHUB_TOKEN`; reads need Issues read and `--force` needs Issues write
permission. Requests go only to api.github.com, do not follow redirects, read responses of at most 1 MiB, and
time out after 30 seconds each. Errors report status codes without echoing response bodies. A failed write
names its label; changes written before it remain, and rerunning the command applies the rest.

`--forge` is required and names the forge that hosts `--repository`; no forge is the default. The paragraphs above
describe `--forge github`. With the address of a Forgejo instance, such as `--forge https://codeberg.org`, the command
synchronizes the labels of `--repository` on that instance, through `<url>/api/v1/repos/<owner>/<name>/labels`. The address must be HTTPS without
user information, a query, or a fragment. A preview reads a public repository without a token; `--force` reads the
token from `FORGEJO_TOKEN` and sends no request without one, and never uses a GitHub token. Forgejo edits a label by
its ID, so an update goes to the ID that the listing read for the label. Colors are sent as `#rrggbb`, as the Forgejo
API documents, and compared without the `#`. The limits, redirects, timeouts, and error reporting are those of GitHub.
The other `github` commands work only with GitHub and have no `--forge` option.

### Branch protection

`github sync-settings --repository owner/name` reads the `branchProtection` section:

- `requiredChecks` is a nonempty array of check names as GitHub shows them: `<caller job name> / <called job name>` for a reusable workflow. Only a
  result that GitHub Actions reports counts.
- `requiredApprovals` is the number of approving reviews, from 0 to 10, and 0 when absent.

```json
{ "version": 1, "branchProtection": { "requiredChecks": ["Validate / Require every selected job"], "requiredApprovals": 1 } }
```

The command sets the repository to squash merges only, with the title and text of the pull request, and to delete merged branches. It creates or updates
the active ruleset `default` for the default branch: no deletion, no forced push, signed commits, a pull request with the approvals, resolved
threads and a new review after a push, and the required checks on a branch that is up to date. Other rules of that ruleset, its bypass
actors and other rulesets stay as they are. The required checks
and the number of approvals become the configured ones, also when the ruleset asked for more. A ruleset `default` that covers anything but the default branch is refused. Without `--force` the command prints what it would change and writes nothing.

It reads `GH_TOKEN`, then `GITHUB_TOKEN`, which needs the Administration permission of the repository to write. A preview with a token that cannot see
the merge settings reports them as different. Requests have the limits of `github sync-labels`. There is no such command for Forgejo.

## Repository baseline

`baseline verify` and `baseline apply` read the `baseline` section and keep a set of repository files at the
content the configuration produces. The tool names no forge, owner, or host; the consumer picks every path.
`baseline` is unrelated to `security baseline`, which verifies the security documents.

- `repositoryName` (1 to 100 letters, digits, `.`, `-`, `_`) and optional `defaultBranch` (default `main`) are the
  only variables: `@@repositoryName@@` and `@@defaultBranch@@` in content are replaced by plain text. An unknown
  `@@name@@` is an error. Nothing is executed or included.
- `files` is a nonempty array. Each entry has a `path` (repository-relative, no `.git` directory at any depth, no segment that
  contains `~` or ends in `.` or a space, not a JSON file other than a `testconfig.json`, unique ignoring case) and exactly one of `profile` or `source`. `profile` is an embedded generic file: `gitattributes`,
  `editorconfig`, `gitignore`, `readme`, `pull-request-template`, `issue-form-bug`,
  or `issue-form-feature`.
  `source` is a repository-relative template file of at most 1 MiB that supplies the content, as for `CODEOWNERS`
  and CI workflow wrappers. `overwriteExisting` (default `false`) allows replacing an existing file that is
  unmanaged or edited by hand.
- Every written file carries a marker comment that holds the SHA-256 of the rest: `<!-- -->` for `.md`, `.props` and
  `.targets`, `//` for `testconfig.json`, and `#` for every other file. It is the first line, except after a shebang line or an XML declaration,
  which stay first. A solution or project file (`.sln`, `.slnx`, `*proj`) is refused, because tools rewrite it.
- JSON has no comments, so a JSON file is refused, with one exception: `testconfig.json` and
  `<name>.testconfig.json`, the configuration of a test application. Microsoft.Testing.Platform accepts a comment
  there, and a test of this tool runs a test application on a marked file, with a section of the test framework
  and one of an extension. An editor or a strict JSON tool may still flag the comment.
  A file is `current`, `missing`, `outdated` (marked, unedited, desired content changed), `modified` (marked, edited
  by hand), or `unmanaged` (no marker, different content). Line-ending differences are not drift; files are written
  with LF.

Embedded profiles, all generic: `gitattributes` (LF policy, CRLF for `.cmd` and `.bat`, binary extensions,
and explicit merge resolution for `packages.lock.json` and `packages.*.lock.json` at any depth while retaining LF text diffs),
`editorconfig` (UTF-8, LF, final newline, indentation), `gitignore` (environment files, logs, temporary files, OS
and IDE folders), `readme` (skeleton using the two variables), `pull-request-template`, `issue-form-bug`,
`issue-form-feature` (YAML issue forms that GitHub and Forgejo read), `pre-commit-diff-check` (staged whitespace),
`pre-push-diff-check` (pushed tip whitespace), `commit-msg-conventional` (Conventional Commits), the
.NET SDK bootstrap scripts `sdk-bootstrap` (shell) and `sdk-bootstrap-powershell` (PowerShell; see
[Verifying the pinned .NET SDK](#verifying-the-pinned-net-sdk)), and `tool-bootstrap` (shell; see
[Installing the pinned tools](#installing-the-pinned-tools)).

The profiles `msbuild-entry-props` and `msbuild-entry-targets` write a `Directory.Build.props` and a
`Directory.Build.targets`; the entry must name a file of that name. Such an entry file holds no settings. It imports
the file of the same name above it, when there is one, and then every `.props` or `.targets` file directly in the
folder `msbuild` beside it, in the order of the file names:

- A shared setting is a managed file of that folder, one file for each concern, with a `source` or a profile.
- A repository's own settings are further files of that folder, which the baseline does not touch. A setting that
  has to win over the targets of a package goes into a `.targets` file.
- A file name starts with two digits and a hyphen, such as `10-coverage.props`. Shared files use `00` to `49` and a
  repository's own files `50` to `99`, so the repository's settings win. The baseline does not check the names.
- `baseline verify` reports what lies in that folder without being imported: a file with another extension and a
  directory. When only one of the two entry files is managed, the files for the other one are reported too.

The profiles `test-props` and `test-config` give every test project the same runner and coverage filters. They work
together with the entry file:

```json
"files": [
  { "path": "tests/Directory.Build.props", "profile": "msbuild-entry-props" },
  { "path": "tests/msbuild/10-tests.props", "profile": "test-props" },
  { "path": "tests/testconfig.json", "profile": "test-config" }
]
```

- `test-props` selects the Microsoft.Testing.Platform runner of xUnit.net and links the `testconfig.json` beside the
  entry file into every test project. The entry must name a `.props` file directly in a folder `msbuild`. A build fails
  when that `testconfig.json` is missing.
- `test-config` holds the `Coverlet` section with a Cobertura report and without test assemblies, migrations and generated
  code. It names no application: without an `include` filter Coverlet covers every assembly whose sources it finds, so
  the assemblies of packages stay out. The entry must name a file called `testconfig.json`.
- A repository's own settings go into a file such as `tests/msbuild/50-tests.props`: the package references of its test
  projects with their versions, `OutputType`, or another file to link, such as `xunit.runner.json`.
- Microsoft.Testing.Platform reads one configuration file, so a coverage filter of a repository is an argument in that
  file: `<TestingPlatformCommandLineArguments>$(TestingPlatformCommandLineArguments) --coverlet-include "[Example.*]*"</TestingPlatformCommandLineArguments>`.
  An argument replaces the value of `testconfig.json`, so `--coverlet-exclude` repeats the shared filters it keeps. A
  test application without `coverlet.MTP` rejects these arguments. `dotnet test` and `dotnet run` pass them; a test
  application that is started directly does not get them.
- Do not set a filter with a `TestingPlatformCommandLineOptionDefault` item, and do not put a second `testconfig.json`
  into a test project: either one makes the build write `<name>.testconfig.json`, which is read instead of the shared file.

`gitConfig` is an array of `{key, value, overwriteExisting}` repository-local Git settings, set with
`git config --local` and never by editing `.git/config`. Only these keys are accepted: `init.defaultBranch`,
`pull.ff`, `pull.rebase`, `push.autoSetupRemote`, `push.default`, `fetch.prune`, `rebase.autoStash`,
`commit.gpgsign`, `tag.gpgsign`, `gpg.format`, `user.useConfigOnly`, `core.autocrlf`, and `core.eol`. Keys that can
run code or redirect authentication, such as `core.fsmonitor`, `core.sshCommand`, `core.pager`, `core.editor`,
`credential.*`, `alias.*`, `include*`, and `url.*.insteadOf`, are rejected. A value has 1 to 200 characters, no
control characters, and does not start with `-`. `hooks` has a `directory` (default `.githooks`, a tracked
directory) and `hooks`, each with a `name` (`pre-commit`, `prepare-commit-msg`, `commit-msg`, `post-commit`,
`pre-merge-commit`, `post-merge`, `pre-rebase`, `post-checkout`, or `pre-push`), a `profile` or `source`, and
`overwriteExisting`. Hook files carry the marker after the shebang line and are executable on POSIX systems; a hook
that lost the bit is drift. `apply` sets `core.hooksPath` to the directory, the only way the baseline sets it, and
writes nothing into `.git/hooks`. `overwriteHooksPath` allows replacing a different existing `core.hooksPath`. When
`gitConfig` or `hooks` is present, `--root` must be the top level of a Git repository.

`baseline verify` lists each file that is not current on standard error and exits 1. `baseline apply` prints
`preview:` lines for each file it would create, update, or overwrite and writes with `--force`, in one rollback
batch. A `modified` or `unmanaged` file without `overwriteExisting` is a conflict: it is reported on standard
error, nothing is written, and the command exits 1, in a preview too, because a preview that would fail under
`--force` must not exit 0. Applying an up-to-date repository changes nothing. Missing
parent directories are created, and those that a failed apply created are removed again when empty. Git settings
are set after the files; a failure there leaves the files in place and rerunning is idempotent.

## Starting a repository

`new` starts a repository that has no `.config/sharedkernel-repo.json` yet. It plans a baseline in memory from the
chosen language and features, writes the files and the configuration in one rollback batch, and runs `git init`. Afterwards
`baseline verify` and `baseline apply` work on the repository. See the
[repo new command ADR](../../docs/adr/20261108-repo-new-command.md).

| Option | Meaning |
| --- | --- |
| `--root <path>` | The directory to create or fill. Defaults to the current directory. |
| `--name <name>` | Repository name for the README. Defaults to the last segment of `--root`. |
| `--branch <name>` | Default branch. Defaults to `main`. |
| `--language <id>` | `none` (default), `dotnet`, `shell`, or `nix`. A language selects content for the features you request. |
| `--sdk-version <v>` | The .NET SDK version, such as `10.0.100`, that `global.json` pins and `Directory.Build.props` targets. Needed by the `global-json` and `build-props` features. |
| `--feature <id>` | A feature in the exact selection. Repeat to select several. |
| `--with <id>` | A feature to add to the language defaults. Repeat to add several. Use without `--feature`. |
| `--license-source <path>` | Caller-owned template for `LICENSE`. |
| `--security-source <path>` | Caller-owned template for `SECURITY.md`. |
| `--codeowners-source <path>` | Caller-owned template for `CODEOWNERS`. |
| `--owner <text>` | Value of `@@owner@@` in a policy source. |
| `--copyright-holder <text>` | Value of `@@copyrightHolder@@` in a policy source. |
| `--devcontainer-image <image>` | Caller-selected SHA-256 pinned image for the `devcontainer` feature. |
| `--forge <kind>` | Selects `github` or `forgejo` pull request templates and issue forms. |
| `--ci-policy <path>` | Caller-owned JSON policy for the selected forge's pull request workflow. Requires `--forge`. |
| `--tool-manifest-source <path>` | Caller-owned native local tool manifest, required with `tool-manifest`. Relative paths start at the invocation directory. |
| `--pack <directory>` | A directory with a `repo-pack.json`, whose files and labels the repository gets. Repeat to use several. See [Packs](#packs). |
| `--pack-value <name>=<value>` | A value that a selected pack needs. Repeat for each value. |
| `--nuget-local-feed <path>` | Directory relative to the generated repository for the optional local source in `nuget-config`. |
| `--nuget-local-package <pattern>` | Exact package ID or prefix ending in `*` to map to that feed. Repeat for multiple patterns. |
| `--force` | Writes instead of previewing. |

The features are `readme`, `gitignore`, `gitattributes`, `editorconfig`, `hooks` (a tracked `pre-commit` hook and
`core.hooksPath`), `git-config` (`init.defaultBranch`, `pull.ff`, `fetch.prune`), and `signed-commits`
(`commit.gpgsign`, `tag.gpgsign`, `gpg.format=ssh`). The default write-once features include `agents` (`AGENTS.md`)
and, with `--language dotnet`, `global-json`, `nuget-config`, and `build-props`. These files either lack a comment
syntax for the marker or are meant for the owner to edit. An existing write-once file is a conflict.

`AGENTS.md` is an [open format](https://agents.md/) that coding agents share, so the scaffold writes no file for a
single vendor and leaves an existing one alone. Claude Code 2.1.277 and later reads `AGENTS.md` when no `CLAUDE.md`
exists in the working directory or above it; an earlier version needs a `CLAUDE.md` that contains `@AGENTS.md`.
[Claude Code project instructions](https://code.claude.com/docs/en/memory)

`nuget-config` defaults to nuget.org as the package source, with source mapping, and uses it as the only
[audit source](https://learn.microsoft.com/nuget/concepts/auditing-packages#audit-sources), so the audit stays on
nuget.org when a feed is added and NuGet reports `NU1905` when the source provides no vulnerability data.
The standard features for the language and `pre-commit` are selected by default. Use
`--with signed-commits` to keep the defaults and enable signing. Supply a signing key before committing.
Add `--with pre-push-hook` for a local whitespace check at each updated ref tip. It clears inherited Git environment
variables and skips ref deletions. Hosted CI still performs the full verification. Add `--with commit-msg-hook` to run
the Conventional Commit check using the repository's restored `ci` .NET tool. The scaffold installs
selected hooks under the tracked `.githooks` directory and sets `core.hooksPath`.
An unknown language or feature, an invalid name, an existing configuration
file, or a conflict with an existing unmanaged file or different Git setting is reported on standard error and the
command exits 1, in a preview too, with nothing written. The content is neutral: no owner, copyright holder, forge, or
host is embedded.

Each supplied policy source must be a UTF-8 file of at most 1 MiB. Relative source paths are resolved from the
invocation directory. Alongside `@@repositoryName@@` and `@@defaultBranch@@`, sources can use `@@owner@@` and
`@@copyrightHolder@@` with their corresponding options. Use `--owner=@your-team` for a handle with a leading `@`.
A missing source or placeholder value aborts a preview or
write before Git initialization. License, security, and code owner files are written once at the repository root. Source paths and
rendering values are used for the scaffold operation and remain outside the generated baseline configuration.

### Extracting a repository from another one

```sh
git clone --no-local --no-tags --single-branch <source-repository> <directory>
dotnet repo extract-cluster --root <directory> --cluster AI --repository owner/source --path LICENSE
dotnet repo extract-cluster --root <directory> --cluster AI --repository owner/source --path LICENSE --force
```

`extract-cluster` reduces a fresh clone to the projects of one cluster and keeps their history. The cluster comes from the
`project-clusters` block of `docs/architecture/generated-diagrams.json`, or of the file that `--config` names, which also draws the
[cluster diagram](../../docs/architecture/README.md) and limits project references. A test project under `tests` follows the
project with the longest name that its own name starts with. The code metrics allowances of each project come along. One that follows no project is named on standard error; keep
it, and any other tracked file or directory, with `--path`. A directory ends with `/`.

The new history shows the names and addresses of the old one. To replace some, such as a private address, name a file in the
[gitmailmap format](https://git-scm.com/docs/gitmailmap) with `--mailmap`. Keep that file outside the clone, because it holds the
addresses that it replaces. It changes authors, committers and taggers, not the text of commit messages, so search those before you push.

Without `--force` the command lists what it would keep, with every earlier name of a kept file. Review those names: the
whole history of each is kept. An earlier name that another file also had, before or after, is left out and named on standard error, so that the
other file does not come along. With `--force`, the command:

1. refuses a clone that is shallow, has changes, or has another branch or a tag, and `git filter-repo` refuses one that is not fresh;
2. follows renames through the history, so that a kept file also keeps the commits from before it moved;
3. rewrites every branch and tag of the clone with `git filter-repo`, which also removes the `origin` remote;
4. turns an issue reference such as `#N` in a commit message into `<owner/name>#N`, so that it does not point at an issue of the
   new repository;
5. writes `provenance/source.json` with the source repository, the source and filtered revisions, the SHA-256 hash of the path list and the version
   of `git filter-repo`, and beside it `paths.txt` and `commit-map`.

The source repository is only read, by your `git clone`. Before you push, look for commit messages that close an issue, such as
`Closes <owner/name>#N`: the push closes that issue if it is open. Commit `provenance/` afterwards. `dotnet repo verify-extraction` then
checks that the path list has its hash, that the commit map joins both revisions, and that the filtered revision is in the
history of `HEAD`. Renaming, building and publishing the new repository are separate steps.

Both `git` and [`git-filter-repo`](https://github.com/newren/git-filter-repo), which needs Python, must be on `PATH`; for
example, `uv tool install git-filter-repo==2.47.0`.

### Forge templates and CI

Use `--forge github` or `--forge forgejo` to add the managed pull request template and bug and feature forms.
They use the selected forge's directory and form syntax. Use `--ci-policy` to also generate its `workflows/ci.yml`.
The workflow is written once and can be edited by the repository owner. `baseline apply` updates managed files.

```sh
dotnet repo new --root ./example --forge github --ci-policy ./ci-policy.json --force
```

Supply the runner label, a container image with a SHA-256 digest, the checkout and check action URLs, and a timeout
from 1 to 360 minutes. The following uses example pins. Fill in the image and actions approved for your repository.
The checkout action must support `persist-credentials: false`. The check action owns the repository's validation steps.

```json
{
  "runner": "ubuntu-latest",
  "image": "registry.example.test/ci/dotnet@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
  "githubActionOrigin": "https://github.com",
  "checkoutAction": "https://github.com/example/checkout@de0fac2e4500dabe0009e67214ff5f5447ce83dd",
  "checkAction": "https://github.com/example/ci/check@043fb46d1a93c77aae656e7c1c64a875d1fc6a0a",
  "timeoutMinutes": 20
}
```

Each action URL must end with a full lowercase commit SHA. For GitHub, set `githubActionOrigin` to the HTTPS
authority used by your GitHub installation's native action resolver. Both URLs must match it. The generated workflow
uses native `owner/repository[/path]@SHA` references and requests read-only contents.
For Forgejo, omit `githubActionOrigin` and supply absolute HTTPS action URLs reachable from the runner.
The generated check job runs on fork
pull requests, which receive a read-only token and no secrets. Repository owners can add a separate workflow
under their own permissions policy. [GitHub workflow syntax](https://docs.github.com/en/actions/reference/workflows-and-actions/workflow-syntax) ·
[Forgejo workflow security](https://forgejo.org/docs/latest/user/actions/reference/)

### Packs

A pack is a directory of templates, so a team or another repository can add files to new repositories without changing this
tool. Its `repo-pack.json` has these properties:

| Property | Meaning |
| --- | --- |
| `version` | `1`. |
| `id` | The name that messages show. |
| `language` | Optional. The `--language` that the repository must have. |
| `values` | Optional. What the caller gives with `--pack-value`: a `name` in ASCII letters, a `description`, and a `kind`, which is `text` (default), `image` for a container image pinned by digest, or `commit` for a full commit SHA. |
| `files` | The files to write once: `source` in the pack, `path` in the repository, in which `@@repositoryName@@` stands for the name, and optionally `forge`, which is `github` or `forgejo`. |
| `requiredChecks` | Optional. The checks that a change needs on GitHub, for the `branchProtection` section of `.config/sharedkernel-repo.json`. |
| `labels` | Optional. Issue labels for `.config/sharedkernel-repo.json`, as [repository labels](#repository-labels) describes them. |

A template can use `@@repositoryName@@` and `@@name@@` for each of its values. A value cannot have quotes, backslashes or control
characters. A file that exists, or that two sources would write, is a conflict. The rules for the `path` of a [baseline file](#repository-baseline) that keep it out of `.git` apply, and links in it are
refused. Use a pack only from a source that you trust: its files can be workflows and settings that run commands.

### A library repository

The pack `packs/library` of this repository starts a repository of .NET libraries that uses the SharedKernel analyzers, test support and workflows:

```sh
dotnet repo new --root ./example --language dotnet --sdk-version 11.0.101 --forge github \
  --feature readme --feature gitignore --feature gitattributes --feature hooks --feature git-config \
  --feature global-json --feature nuget-config \
  --nuget-local-feed .local/sharedkernel-feed --nuget-local-package 'PandaBear.SharedKernel.*' \
  --pack ./packs/library --pack-value scope="Libraries for examples." --pack-value packagePrefix=Example \
  --pack-value authors="Example Authors" --pack-value license=MIT --pack-value repositoryUrl=https://github.com/owner/name \
  --pack-value sharedKernelVersion=<version> --pack-value sharedKernelRevision=<full-sha> --force
```

- The features are listed because the pack brings its own `AGENTS.md`, with the scope of the repository, `.editorconfig`, with the code style of SharedKernel,
  and `Directory.Build.props`, with the version and the details of every package.
- Every shared analyzer checks every project, and each finding is an error. Projects below `src` need documentation and public API files,
  projects below `tests` are xUnit test projects whose name ends with their scope, such as `Example.Tests.Unit`, and projects below `tools` are .NET tools.
- The workflows validate a change, check the title of a pull request, rerun checks and scan for secrets. They name the shared
  workflows by the commit that `sharedKernelRevision` gives, which has to be the `libraryRevision` of the candidate.
- Afterwards, add a project to the solution and run
  [`dotnet ci adopt-candidate`](../SharedKernel.CI.Tool/README.md#adopt-candidate) with the same version. It writes the pin, the local feed and the lock files that the workflows need.
- The pack configures no `links`, `analyzerPolicy`, `targetFrameworks` or `references` section in `.config/sharedkernel-repo.json`, so those checks
  need settings of your own. Create the repository on GitHub yourself, for example with `gh repo create`.
- After the first push, `dotnet repo github sync-settings --repository owner/name` makes the checks of the workflows a condition of every merge.

### Work by coding agents

Use the pack `packs/agent-work` of this repository when coding agents should take issues of the repository to a draft pull request:

```sh
dotnet repo new --root ./example --language dotnet --sdk-version 11.0.101 --pack ./packs/agent-work --pack-value agentImage=mcr.microsoft.com/dotnet/sdk@sha256:<digest> --forge github --force
```

- `.config/sharedkernel-agents.json` says how to restore, test and check a change. It expects the tests below `tests` and lock files for
  the packages, which `build-props` switches on. It is written once, so change it to fit. The image is yours to choose and to renew.
- The labels that show where an issue stands are in `.config/sharedkernel-repo.json`. `github sync-labels` creates them.
- With `--forge`, the form `agent-task.yml` asks for a goal and acceptance criteria, which an agent needs. It sets no label, so nothing
  starts until a person adds `agent: ready`.

### Comparing write-once files

```bash
dotnet repo seed-drift --root ./example --feature agents --feature global-json --sdk-version 10.0.100
```

Repeat `--feature` to choose from `agents`, `global-json`, `nuget-config`, `build-props`, `central-packages`, `tool-manifest`, `check-runner`,
`publication-guard`, and `signature-verifier`. Name a pack with `--pack`, its values and `--forge` as for `new`. Pass the expected `--sdk-version` for `global-json` and
`build-props`. Use `--name` when the name for `AGENTS.md` differs from the
directory name. The check compares UTF-8 files up to 1 MiB, ignoring CRLF versus LF and a leading UTF-8 byte order mark.
It reports `current`, `different`, or `missing` with each selected path and returns 1 for differences, missing files,
or input errors. It reads the files without changing them.

### Central package management and pinned local tools

A repository with locally staged packages can add a feed to the existing `nuget-config` feature. Supply its
repository-relative directory and the package IDs or prefixes that it owns. The feed can be populated after
scaffolding. Use the same options to compare the generated configuration later.

```sh
dotnet repo new --root ./example --language dotnet --feature readme --feature nuget-config --nuget-local-feed .tmp/feed --nuget-local-package 'Example.*' --force
dotnet repo seed-drift --root ./example --feature nuget-config --nuget-local-feed .tmp/feed --nuget-local-package 'Example.*'
```

The generated `local` source receives the specified patterns. NuGet selects exact IDs and longer matching
prefixes before the `*` fallback on nuget.org. The audit source stays on nuget.org. Quote a wildcard pattern
in the shell so the CLI receives the literal asterisk. [NuGet package source mapping](https://learn.microsoft.com/en-us/nuget/consume-packages/package-source-mapping)

With `--language dotnet`, select `central-packages` to create `Directory.Packages.props` with
`ManagePackageVersionsCentrally` enabled. Add each dependency's `PackageVersion` to this file and reference it
from project files using `PackageReference`. [NuGet Central Package Management](https://learn.microsoft.com/en-us/nuget/consume-packages/central-package-management)

Select `tool-manifest` and supply the manifest your team uses. For a repository using the SharedKernel tools, this
source can pin `PandaBear.SharedKernel.CI.Tool` (`ci`), `PandaBear.SharedKernel.RepoConfig.Tool` (`repo`), and
`PandaBear.SharedKernel.Versioning.Tool` (`release`). Additional tools, different package versions, multi-command
tools, and `rollForward` settings are preserved. The source must be a version 1 UTF-8 manifest of at most 1 MiB,
with a boolean `isRoot` and at least one package. Each package needs a concrete NuGet version and at least one
unique command name. The scaffold writes the source text to `.config/dotnet-tools.json` with LF line endings.
Use `dotnet tool list --local` to inspect the pins and `dotnet tool restore` to install them.
[.NET local tools](https://learn.microsoft.com/en-us/dotnet/core/tools/local-tools-how-to-use)

```sh
dotnet repo new --root ./example --language dotnet --feature readme --feature central-packages --feature tool-manifest --tool-manifest-source ./policy/dotnet-tools.json
dotnet repo seed-drift --root ./example --feature central-packages --feature tool-manifest --tool-manifest-source ./policy/dotnet-tools.json
```

Add `--force` to the preview command to create the files. If either selected destination already exists,
creation reports a conflict. For a drift comparison, supply an independent copy of the expected tool manifest.

### Repository checks

Select `--with check-runner` to create the write-once `.config/sharedkernel-checks.json` file.
When selecting an exact feature list with `--feature`, include a managed baseline feature such as `readme`.
Add the checks the repository needs. Each `pathspec` uses Git's index pathspec rules, and each
`command` array names an executable followed by literal arguments. A lane reads the selected
tracked regular-file paths present in the checkout on standard input as NUL-delimited UTF-8. Lanes run in the Git work
tree root. An empty selection fails before the corresponding executable runs.

```json
{
  "lanes": [
    { "pathspec": "docs/*.md", "command": ["./checks/verify-docs"] }
  ]
}
```

```sh
dotnet repo check-tracked --strict
```

A lane returns zero on success, 77 for tooling unavailable, or another code for a failed check.
Tool absence is a skip by default and a failure with `--strict`. The runner reports every lane
and prints the executed and skipped counts. An executed lane is reported with its duration, as `ok: <name> (12.3 s)` or
`FAIL: <name> (exit 1, 12.3 s)`, and the last line with that of the run, as `ran 2, skipped 1 in 40.1 s`. The name of a
lane is its executable. Give lanes that share an executable the optional `name`:

```json
{
  "lanes": [
    { "name": "build", "pathspec": "*.slnx", "command": ["dotnet", "build", "-c", "Release", "--no-restore"] },
    { "name": "installer fixture", "pathspec": "tests/Installer/Verify.cs", "command": ["dotnet", "run", "--file", "tests/Installer/Verify.cs"] }
  ]
}
```

Lanes run in the order of the file and know nothing of each other. A lane that reads what an earlier lane wrote, such as
a fixture that starts a built program, names the inputs of that lane in its own `changes`, so `--base` selects both. No executed lane is a failure. Use `--config` to
select another repository-relative configuration. Run these commands only with check files and
executables you trust.

With `--base <commit>`, a lane runs only when a file that differs between that commit and `HEAD` matches its `pathspec`
or one of its `changes`. `changes` is an optional array of pathspecs that names what else the result of the lane depends
on, such as the shared build files of a build. An exclusion in `changes` does not apply to `pathspec`:

```json
{
  "lanes": [
    { "pathspec": "docs/*.md", "command": ["./checks/verify-docs"] },
    { "pathspec": "*.csproj", "changes": ["src/**", "tests/**", "*.props", "*.targets", "*packages.lock.json", "global.json"], "command": ["./checks/build"] }
  ]
}
```

- A selected lane reads all of its tracked files on standard input, not only the changed ones.
- A removed file counts as a change, and a renamed file counts under its old and its new path. Changes that are not
  committed do not count.
- Any other lane is reported as `skip: <name> (no changed files)` and counts as skipped, also with `--strict`. A run in
  which every lane is skipped for this reason succeeds.
- A `pathspec` that matches no tracked file fails the lane, whether or not an input changed.
- Every lane runs, and a `run every lane: <reason>` line says why, when the value is empty, the commit is not in the
  checkout, Git cannot compare the commits, or the check configuration itself changed.

The base must be a commit that already passed the checks, and the checkout must hold it. In a workflow the job always
runs and reports its status, while a change to the documentation skips the build lanes. The base depends on what the
forge checks out for a pull request:

- GitHub checks out a merge commit. `dotnet ci resolve-base` finds its first parent, which needs a fetch depth of 2, and
  writes `base_sha`, empty when the event has no base:

  ```yaml
  - id: base
    env:
      EVENT_NAME: ${{ github.event_name }}
      PUSH_BEFORE: ${{ github.event.before }}
    run: dotnet ci resolve-base --event "$EVENT_NAME" --push-before "$PUSH_BEFORE" --github-output "$GITHUB_OUTPUT"
  - env:
      BASE_SHA: ${{ steps.base.outputs.base_sha }}
    run: dotnet repo check-tracked --strict --base "$BASE_SHA"
  ```

- Forgejo checks out the head of the pull request, whose first parent is only the previous commit of the branch. Do not
  use `resolve-base` for its pull requests: earlier commits of the branch would not count. Fetch the whole history and
  pass the base of the event, which is empty for any event but a pull request:

  ```yaml
  - env:
      BASE_SHA: ${{ github.event.pull_request.base.sha }}
    run: dotnet repo check-tracked --strict --base "$BASE_SHA"
  ```

With `--isolated` the command checks the commit that is checked out and not the files of the work tree, which is what a
job wants that must not trust what an earlier step left behind:

```sh
repo check-tracked --isolated --strict --base "$BASE_SHA"
```

- It fetches `HEAD`, and the base when the checkout holds it, into a scratch repository and runs there. Uncommitted
  changes are not checked, a lane cannot change the work tree, and the scratch repository is deleted afterwards.
- When the commit holds `.config/sharedkernel-repo.json`, it applies the baseline in the scratch repository first. The
  run fails before any lane when the baseline cannot be applied, changes a tracked file or creates a file: every managed
  file is then accounted for by the commit.
- A lane starts with these environment variables of the caller and no other: `PATH`, `HOME`, `TMPDIR`, `DOTNET_ROOT`,
  `DOTNET_CLI_HOME`, `DOTNET_CLI_TELEMETRY_OPTOUT`, `XDG_DATA_HOME`, `XDG_CACHE_HOME`, `LANG`, `LC_ALL` and `CI`. It
  also gets `GIT_TERMINAL_PROMPT=0`, so Git fails where it would ask for a credential. A forge token of the job does not
  reach a lane. A lane that needs another variable sets it in its command, for example
  `["env", "NUGET_PACKAGES=/cache", "dotnet", "build"]`.
- An executable without a directory is found on `PATH`, never in the commit.

The reduced environment is not a sandbox. A lane runs as the same user as the job and can read what that user can read,
including the files and the process information of the job. Check a commit that you do not trust only in a job that
holds no secret, or behind a boundary of the runner such as a container without the token.

### Verifying signed commits

Select `--with signature-verifier` to create a write-once `.config/allowed_signers` template.
Add the repository's authorized SSH public keys using the
[OpenSSH allowed signers format](https://man.openbsd.org/ssh-keygen#ALLOWED_SIGNERS), then commit the file
to the protected branch before requiring the check.

Run a trusted, pinned installation of the tool from a checkout with complete history. Give it the protected
base and actual change head from the forge event. The event's head identifies the submitted commits and excludes the forge's synthetic
test merge from the range.

```sh
dotnet repo verify-commit-signatures --base "$BASE_COMMIT" --head "$CHANGE_HEAD"
```

The tool reads the protected base's signer file directly from Git and verifies every commit in
`base..head`. An empty range, an unavailable ref or signer file, or an unverified commit fails the check.
Key lifetime options such as `valid-before` apply at the recorded commit time. The check requires
Git with SSH signature support and OpenSSH 8.8 or newer for key lifetime options.

### Signing the commits of an agent

An agent that commits without a key leaves the signature to a person. Both commands sign in the checkout of that person
with their own Git configuration, `user.signingkey`, SSH or GPG agent, and credential helper, so set up signing and its
trust (`gpg.ssh.allowedSignersFile` for SSH keys) first. They need Git 2.34 or later, which has SSH signatures and the options with which the commands read the origin of each
setting, and refuse an older one.

**Run the `signing` commands from a directory that the agent cannot write, with `--root <checkout>`.** `dotnet` looks for a
tool manifest (`.config/dotnet-tools.json`), a `NuGet.Config` and a `global.json` in the current directory and the ones above
it, and `global.json` can name an SDK inside the tree. In the checkout the agent chooses them, and with them the program that
gets your key, before any check of that program can run. So install the tool from a manifest outside the checkout, as below, or
globally with `dotnet tool install --global`, which makes the command `repo` instead of `dotnet repo`. Never run it through the
tool manifest, `NuGet.Config` or `global.json` of the checkout.

Read the preview, and then name the value on its last line:

```sh
cd <directory with your own tool manifest>
dotnet repo signing sign-head --root <checkout>
dotnet repo signing sign-head --root <checkout> --force --review <value>
dotnet repo signing sign-branch --root <checkout> --base origin/main
dotnet repo signing sign-branch --root <checkout> --base origin/main --force --review <value>
```

Take the review value only from a preview that you ran and read yourself, never from text that someone or something handed
you, such as the message of an agent. The value proves that nothing changed since that preview, not that someone read it.

`sign-head` adds an empty commit `chore: attest <id>` with your signature on top of `HEAD` when `HEAD` has no trusted
signature of the key that you selected; a signature of another trusted key does not count. You are its author and committer.
It keeps the reviewed commit, and staged and unstaged changes.

`sign-branch` replaces the commits since the merge base with `--base` by one signed commit and pushes it to the upstream
of the branch. The commit has the tree of the branch, the author of its first commit, and every subject and body.

- The preview shows one line each for the branch, the commit that you review, its tree, the parent of the signed commit, the
  committer that it names, and the fingerprint and format of the key that signs; for a GPG key that is its primary
  fingerprint. `sign-branch` adds the base, the author and author date, the remote, its branch and push address, the tracking
  reference that follows the push, and the remote commit that the push may replace. Every line of the message starts with
  two spaces, `|` and a space, and the summary is repeated below it, so a message cannot pass for the output of the command.
  Control characters are escaped, such as `\u202E`, and a backslash is doubled. In a detail, every space after another one
  and every unusual blank are escaped, too, and so is a space at the end. An author of more than 200 characters ends with
  `\... (cut, <n> characters)`, and the review value covers all of it. No other value is cut: a committer, branch, base, remote name,
  push target, tracking reference or address of more than 200 characters is refused as too long to review.
- `sign-branch` names the push address, and the address of a base on another remote, before it connects to them, also with `--force`.
  Stop it when a host is not the one that you expect, before you confirm a key or enter a password.
- The last line, `review: <value>`, is a SHA-256 of everything that the preview shows. `--force` requires the complete value
  with `--review`. Before it signs, changes a reference or pushes, the run reads everything again and is refused when anything
  differs, such as a commit that was added, another push target, tracking reference or address, another base, committer or key, or a newer remote
  commit. Preview and review again then. When nothing is left to sign, the run names the commit that has your signature
  and changes nothing, whichever value it got.
- `--base` takes a full commit id or a remote-tracking branch, such as `origin/main`. A local branch is refused, and so is a
  name that a local branch or a tag shares with the remote-tracking branch.
- The checkout can move a remote-tracking branch, so `sign-branch` asks the remote for the branch of that name and
  refuses the base when the parent of the signed commit is not in it. When the remote has a newer commit that you did not
  fetch, fetch it first. A base on the remote that receives the push is checked at the push address. A base on another remote is
  checked at the address that this remote fetches from, which follows the same rules as a push address and is shown as
  `base address`. The name must belong to exactly one configured remote.
- With a base on another remote, `sign-branch` also asks the push address for its default branch and for the branch with the
  name of the base. When neither of them nor the upstream branch has the parent of the signed commit, the preview shows a
  line `warning:` right above the review line, because the push may publish commits before the base that the push remote does
  not have. A fork that is behind gets this warning, too.
- When a remote pushes to a fork through `pushurl`, the fork must have the base. Otherwise update the branch of the fork, or add
  the original repository as a remote of its own and use its branch, such as `--base upstream/main`.
- A commit id as the base cannot be checked: the preview shows a line `warning:` right above the review line. Everything before
  such a base is published without being shown.
- A preview of `sign-branch` contacts the remote to read its branch, and that of the base. Neither preview signs, pushes or changes a reference.
- `sign-branch` refuses a branch or upstream named `main` or `master`, the base branch, the default branch of the remote, a
  branch without a remote-tracking upstream, and staged changes. Unstaged changes and untracked files are no obstacle
  and stay as they are: the signed commit has the tree of the reviewed one, and the run neither compares nor changes a file of the working tree.
- The upstream branch does not have to exist: the preview then shows `remote commit: none (the branch is created)`, and the push
  succeeds only while the remote still has no branch of that name. A branch that appeared since is refused. The upstream
  branch must have the name of the local branch then. A remote without a default branch is refused, because a first branch
  would become the default: publish the default branch first. Configure the
  upstream of a branch that was never pushed with `git config branch.<name>.remote <remote>` and
  `git config branch.<name>.merge refs/heads/<name>`, because `git branch --set-upstream-to` needs a fetched branch. There is no
  option for the remote, so the destination always comes from one place. When a fetched branch is gone from the remote, remove
  its tracking reference first, for example with `git fetch --prune`.
- A shallow repository is refused, because it hides commits. Fetch the full history with `git fetch --unshallow`.
- A remote branch that exists must be at the commit that you fetched, and your branch must contain it. The push has a lease on that
  commit, so a commit that someone else pushes is never replaced: fetch and review it, then run the command again.
- The signed commit is kept under `refs/signing/` until the push is confirmed. After a refused push, or an answer that was
  lost, preview and run the command again: it continues with the same commit when your selected key signed it, and its tree, parent,
  author and message are those of the preview. After a change of the key or of your name it signs again. When the branch
  gets new commits first, the reference of the earlier attempt stays; list such references with
  `git for-each-ref refs/signing`.
- The upstream needs exactly one push address: an `https://` URL without a user name, or an `ssh://` URL or `host:path`
  without a password and with a user name of at most 64 characters. Every other address is refused, such as `http://`, `git://`, `file://`, a local path or a remote
  helper like `ext::`. Set `remote.<name>.pushurl` to the final address when several `insteadOf` rules apply to it.
- With a GPG key, `user.signingkey` can be a fingerprint, a key ID or an address, but it must select exactly one secret key.
  The key must be certified in your keyring: a good signature of a key with unknown validity is not trusted. Your own
  `gpg.minTrustLevel` applies when it is stricter. Keys of `gpg.format=x509` are not supported.

#### What the repository cannot decide

Whoever made the commits can also write the working tree and `.git`. Both commands list the configuration first and refuse
the run when the configuration of the repository or of its worktree has one of these settings. Keep them in your global or
system configuration, or in `GIT_CONFIG_*` variables. A setting for one repository can stay in your global configuration in a
file that `[includeIf "gitdir:<path>/"]` includes:

- `alias.*`, because Git runs `alias.credential-<name>` for a credential helper `<name>` that is not installed
- `credential.*`, `filter.*`, `gpg.*`, `hook.*`, `http.*`, `include.*`, `includeIf.*`, `protocol.*` and `url.*`
- `lfs.*`, except `lfs.repositoryformatversion` and `lfs.<url>.access`, which Git LFS writes itself
- `core.alternateRefsCommand`, `core.askPass`, `core.gitProxy` and `core.sshCommand`
- `extensions.partialClone`, `push.gpgSign`, `ssh.variant` and `user.signingkey`
- `remote.*.receivepack`, `remote.*.uploadpack`, `remote.*.vcs`, `remote.*.proxy`, `remote.*.promisor` and
  `remote.*.partialCloneFilter`, so a partial clone is refused

The message shows a subsection as `*`, because it can hold a credential; `git config --local --name-only --list` shows the
names, and with `--worktree` instead of `--local` those of the worktree. The own values of `core.fsmonitor` and
`push.pushOption` have no effect. A `core.hooksPath` of the repository, such as the one the baseline sets when it manages
[hooks](#repository-baseline), is no obstacle: the commands run no hook file, whichever directory is configured.

Your global or system configuration, and every file that it includes, must be outside of the working tree and the Git
directory, also when only a link leads there. That matters for a repository with your dotfiles: an agent that can write it can
write your configuration, so its commits cannot be signed with a configuration that is linked into it.

A file of `gpg.ssh.allowedSignersFile`, `gpg.ssh.revocationFile` or an SSH `user.signingkey` inside the working tree or the
Git directory is refused, too, also when only a link leads there.

A program inside the working tree or the Git directory is refused as well, also when your own configuration names it or only
a link leads there. This covers `gpg.program`, `gpg.*.program`, `core.sshCommand`, `core.askPass`, `core.gitProxy`,
`core.editor`, `credential.helper`, `credential.*.helper` and `hook.*.command` of your configuration, and the variables
`GIT_SSH`, `GIT_SSH_COMMAND`, `GIT_ASKPASS`, `SSH_ASKPASS`, `GIT_EDITOR` and `GIT_PROXY_COMMAND`. The programs `gpg`,
`gpgsm`, `ssh` and `ssh-keygen`, which Git starts when no setting names another one, are looked up in the `PATH` as well:

- A name without a directory is looked up in the `PATH` that Git gets, and refused when it is a link into the repository. A
  credential helper without `!` is looked up as `git-credential-<name>`. A name that is not in the `PATH` is accepted, also when
  Git finds it in its own program directory.
- A relative path starts at the top directory of the working tree, so it is refused. That holds for a credential helper
  without `!` that is not an absolute path, too.
- `~/` stands for your home directory, and `~name/` is refused as a relative path. `~/` counts where Git or a shell expands it: in `gpg.program`, `gpg.*.program`, `core.sshCommand`,
  `core.editor`, `hook.*.command`, a credential helper with `!`, `GIT_SSH_COMMAND` and `GIT_EDITOR`. Git before 2.51 does not
  expand it in the `gpg` settings, so a file under a directory `~` of the working tree is refused there. In the other settings
  and variables, and in quotes, `~/` is a relative path.
- In a shell command, which is the value of `core.sshCommand`, `core.editor`, `hook.*.command`, `GIT_SSH_COMMAND`, `GIT_EDITOR`
  or a credential helper with `!` or an absolute path, words such as `NAME=value` before the program are skipped. After `env`,
  `exec`, `command` or `nohup`, every later word that is neither an option nor `NAME=value` is checked as well, because an
  option such as `env -u NAME` takes the word after it. The first `sh`, `bash`, `zsh` or `dash` ends these words. After it,
  only the script is checked, which is the first word that is neither an option nor `NAME=value`: its name is a relative
  path.

Nothing else of a shell command is followed: not the text after `sh -c` or after another option of one dash with a `c`, such
as `bash -norc`, a value that is attached to an option, such as `env -S<command>` or `env --split-string=<command>`, the
script after an option of a shell that takes a value, such as `bash --rcfile <file> <script>`, a word after an option value
that has the name of a shell, such as `env -u sh`, what
comes after an operator such as `;`, `&&` or `|`, a function such as `!f() { ...; }; f`, or what another program starts. A path
with a shell variable is refused. Other arguments are not checked: do not configure one that names a file of the repository
to run.

No program is looked up in the repository: the commands and everything that they start get a `PATH` without relative directories and
without those inside the working tree or the Git directory, such as an activated `.venv/bin` or `node_modules/.bin`. Every
step uses the repository that was checked, also when `core.worktree` leads to another one, and a run stops when the files of a
linked worktree lead to another repository by the time that it changes a reference. A run is refused when its directory
is not in the working tree that the repository names.

#### Exit codes of the signing commands

| Command | 0 | 1 | 2 |
| --- | --- | --- | --- |
| `sign-head` | `HEAD` has a trusted signature of your selected key, or got it. | The preview found a commit to sign. | The run was refused or a step failed; the branch is as before. |
| `sign-branch` | The branch is one commit with your signature on the remote. | The preview found commits to sign. | The run was refused or a step failed. The message says when the commit is published and only the local branch did not follow. |
| `create-key` | The key pair exists, matches and belongs only to you. | Not used. | No key is ready. |
| `verify-key` | The account lists the key. | The account does not list the key. | An input is invalid, or GitHub gave no complete answer. |
| `import-web-flow-key` | The keyring has the current key with a certification. | A step is left: the import, or after it the certification, also with `--force`. | The file or the key in the keyring was refused, or `gpg` failed. |

A command-line error, such as `--force` without `--review`, a missing `--root` directory, and a cancellation also exit
with 1, as in every command of the tool.

A local Git call has 30 seconds; signing and each call to the remote have five minutes, so that you can confirm a key. A
refusal quotes at most 20 lines that a failed local Git command wrote. It names a failed call to the remote without its text.

### Managing signing keys

Run these commands from a directory outside the checkout, too, as described in
[Signing the commits of an agent](#signing-the-commits-of-an-agent). They take no `--root`: a relative path resolves from the
current directory.

```sh
cd <directory with your own tool manifest>
dotnet repo signing create-key --path ~/.config/agent/signing --comment agent@example.com
dotnet repo signing verify-key --account example-agent --public-key ~/.config/agent/signing.pub
dotnet repo signing import-web-flow-key --file web-flow.gpg
dotnet repo signing import-web-flow-key --file web-flow.gpg --force
```

- `create-key` writes an Ed25519 key without a passphrase, readable and writable by only its owner, and its `.pub` file,
  and prints the public key. Whoever can read the file can sign with it. The command never replaces a private key: a run
  with an existing key checks it and its `.pub` file, which it derives when it is missing. A `.pub` file whose private key
  is gone is kept under another name. The key must be a regular file of yours with mode 0600, not a link, in a directory of
  yours that neither the group nor others can write. On macOS, root passes the check of the directory's owner. On Windows, access control lists stand in for the modes: no account
  besides yours, administrators, and the system may have access to the key or change its directory, and the directory must not
  be a link.
- `create-key` and `import-web-flow-key` start no program of a checkout around the current directory or the path that you name.
- `verify-key` compares the public key with the
  [public signing keys](https://docs.github.com/en/rest/users/ssh-signing-keys) of a GitHub account and sends no token. The
  file must hold one key on one line. A listed key is not enough for a verified commit: its committer address must also be a
  [verified address](https://docs.github.com/en/authentication/managing-commit-signature-verification/about-commit-signature-verification)
  of the account.
- `import-web-flow-key` lets Git check the signatures of the commits that GitHub makes on its website. The file, a copy of
  <https://github.com/web-flow.gpg>, must hold the current key `968479A1AFF927E37D1A566BB5690EEEBB952194`, and the only other
  key that it may hold is the older `5DE3E0509C47EA3CF04A42D34AEE18F83AFDEB23`. The tool contains both fingerprints. A
  preview runs `gpg` to read the file and the keyring, and `--force` imports the file. The command prints the `gpg` command
  that certifies the current key and never runs it, because that is your decision. Without a certification the signature is
  good but the validity of the key unknown: `git log --format=%G?` shows `U`, and `git verify-commit` accepts it unless
  `gpg.minTrustLevel` is `marginal` or higher.

### Verifying a retired signing key

`verify-retired-signer` checks an [allowed signers file](https://man.openbsd.org/ssh-keygen#ALLOWED_SIGNERS) after a
signing key was lost or compromised. Bring the public key and the cutoff date from a trusted record.

```sh
dotnet repo verify-retired-signer --allowed-signers "$PWD/allowed_signers" --public-key "$PWD/lost.pub" --lost-before 20240102
dotnet repo verify-retired-signer --allowed-signers "$PWD/allowed_signers" --public-key "$PWD/compromised.pub" --compromised
```

- Every grant of the key counts, whatever its principal and namespaces, also a certificate authority grant.
- A lost key needs at least one grant, and each must be direct and carry `valid-before` at UTC midnight of the date.
  A compromised key must have no grant. A file of comments only grants nothing.
- The public key is one `ssh-ed25519` or `sk-ssh-ed25519@openssh.com` line. Both paths are fully qualified and name
  regular files, not symbolic links. Neither file is changed, and no principal or key is written out.
- The check needs Linux and `/usr/bin/ssh-keygen`, which validates the whole signers file. It does not read Git history
  or certificates of other authorities: verify commits with `verify-commit-signatures`.
- Exit code 0 means the file satisfies the rule, 1 that it does not, and 2 that an input cannot be verified, also an
  empty or missing file. A command-line error exits 1.

### Verifying signer labels

`verify-signer-labels` checks that the comment of each key in an
[allowed signers file](https://man.openbsd.org/ssh-keygen#ALLOWED_SIGNERS) follows one naming convention. The
pattern is an option, so the tool hard-codes no naming.

```sh
dotnet repo verify-signer-labels --file .config/allowed_signers --pattern 'agents@{name}' --principal-glob 'agents*'
```

- `--pattern` holds `{name}` exactly once; the comment must be the pattern with a nonempty name without whitespace.
- `--principal-glob` selects the records the rule applies to: those with a principal matching the glob (`*` and
  `?`, comma-separated and quoted principals are split first). Without it every record is checked. A glob that
  selects no record fails, so a typo cannot pass silently.
- Each record is parsed as `principals [options] keytype base64 [comment]` with quoted principals, comma lists and
  options with quoted values such as `valid-before="20261025Z"`. Blank lines and `#` comment lines are skipped.
- A missing comment, a comment that does not match, a name that an earlier record already uses, and a line that is
  not a record fail with one line each, `Line <n>: <reason>; expected <pattern>`. No key, principal, or comment is
  written out. The file is limited to 1 MiB of UTF-8.
- Exit code 0 means every selected record follows the pattern, 1 a failing record, no selected record, or a pattern
  without `{name}`, and 2 that the file cannot be read. A command-line error exits 1.

### Requiring a closing issue

`verify-closing-issue` checks that a pull request names an open issue that merging it closes, so that a merged pull
request does not leave its issue open. A workflow runs it for each pull request event and requires its status.

```sh
dotnet repo verify-closing-issue --forge https://codeberg.org --repository owner/repository --pull-request 12 --head 0123456789abcdef0123456789abcdef01234567 --linked-label "type: epic"
```

```text
Closes #12
Fixed: owner/name#12
Refs #12
Part of #12
```

The first two lines are closing references, and the last two are links, which count only with `--linked-label`.

- The command reads the pull request from the forge, so an edited description or a run that is started again uses the
  current text. The pull request must be open and its head commit must be `--head`, the full commit ID of the event.
- A closing reference is `close`, `closes`, `closed`, `fix`, `fixes`, `fixed`, `resolve`, `resolves` or `resolved` in any
  case, an optional colon, white space, and `#<number>`, or `owner/name#<number>` for another repository of the same
  forge. The title, the description and the branch name are read. A mention, such as the number alone or after `See`,
  is not one.
- A closing verb directly before its reference, such as `closes#<number>` or `fixes:#<number>`, fails the check with exit code 2,
  also with `--allow-no-reference`: Forgejo closes nothing for that form, so the issue would stay open after the merge.
- In the description, fenced code blocks, block quotes, HTML comments and code spans do not count, and a verb does not
  reach its number across them or across a blank line. A line directly below a quoted line belongs to the quote, and a
  fence or a comment that never ends removes the rest. The title and the branch name are plain text.
- Each referenced issue is read. One that is open and not a pull request satisfies the check, also beside references
  to closed, missing or private issues. The issue API of a forge also answers for the number of a pull request, which
  does not count.
- `--linked-label <label>` also accepts a link, `Ref`, `Refs` or `Part of` in place of the closing verb, to an issue
  that is closed or has that label, for work that finishes nothing by itself: a later change for a closed issue, or one step of a larger
  issue. Links are read only when no closing reference is usable, and a link to an open issue without the label does
  not count. Without the option a link is a mention.
- `--allow-no-reference` passes a pull request that names no issue, for a repository where most changes have none.
  A reference that the pull request does write must still be usable: one to a closed issue or to a pull request fails
  as without the option.
- `--forge` names the Forgejo instance by its address; `github` is refused, because the command works only on Forgejo. `FORGEJO_TOKEN` is sent only with requests for `--repository`, compared exactly;
  issues of other repositories are read anonymously, because the text of the pull request chooses them. The token is
  optional for a public repository.
- The title, the description and the branch name may hold 256 KiB together and 32 distinct references. An answer may
  hold 512 KiB, a request takes at most 30 seconds, and the check ends after 60 seconds. The command follows no
  redirect and uses no proxy.
- Standard output gets a line for each reference that was read, the reference and `open issue`, `closed issue`,
  `pull request` or `not readable`, and the result of a passed check. Standard error says why a check did not
  pass and names each reference with its reason.
- Exit code 0 means that a reference satisfies the check, or with `--allow-no-reference` that there is none, and 1
  that there are references and none does. 2 means that
  there is no reference, that `--pull-request` or `--head` is invalid, that the pull request is closed or has another
  head commit, or that an answer of the forge cannot be verified: a redirect, a timeout, content that is not the
  requested item, or a status other than 200. For an issue, 401, 403, 404 and 410 only mean that it is not readable.
  A command-line error, such as a missing option or an invalid `--forge` or `--repository`, exits 1.

A Forgejo workflow runs the check from the base branch with `pull_request_target`, so the pull request cannot change
it. It checks out no code. The event values reach the command through `env`, never through an expression inside `run`:

```yaml
name: pr-policy
on:
  pull_request_target:
    types: [opened, reopened, synchronize, edited]

concurrency:
  group: pr-policy-${{ github.event.pull_request.number }}
  cancel-in-progress: true

jobs:
  issue-link:
    name: issue-link
    runs-on: docker
    timeout-minutes: 5
    steps:
      - name: Verify the closing issue
        env:
          PR_NUMBER: ${{ github.event.pull_request.number }}
          PR_HEAD_SHA: ${{ github.event.pull_request.head.sha }}
          FORGEJO_TOKEN: ${{ secrets.GITHUB_TOKEN }}
        run: dotnet repo verify-closing-issue --forge "$GITHUB_SERVER_URL" --repository "$GITHUB_REPOSITORY" --pull-request "$PR_NUMBER" --head "$PR_HEAD_SHA"
```

`edited` starts the check again when the description changes, and the concurrency group cancels the run of an older
event for the same pull request. The job image must hold the tool, because the job restores nothing from the pull
request.

### Publication guard

Select `dotnet repo new --with publication-guard --force` to seed an owner-editable
`.config/publication-guard.json` policy and an ignore entry for
`.config/publication-guard.local.patterns`. Supply the repository's rules, then stage the
policy and the files to check. Run `dotnet repo verify-publication` from the repository.
Use `--root <directory>` to select a working tree.

```json
{
  "version": 1,
  "neverTrack": [":(top,glob)private/**"],
  "patterns": [{"id": "example-mailbox", "regex": "@example[.]invalid"}],
  "allowlist": [{"rule": "example-mailbox", "path": "docs/example.md", "reason": "Synthetic example"}]
}
```

`neverTrack` uses Git pathspecs. Pattern rules use Git extended regular expressions and
check staged bytes, paths, and symlink targets. The staged policy is excluded from its
configured patterns so it can declare those patterns. A reasoned allowlist entry exempts
one exact path from one named pattern. It has no effect on a forbidden path.

Put additional private patterns in the ignored local file, one expression per line.
Blank lines and lines starting with `#` after optional whitespace are ignored. The local
file remains untracked. Its absence or an empty pattern set is reported as a skip.
Diagnostics report the failing check without revealing pattern values, paths or matched
content. The check covers the staged index. Publication reviews that include existing
history need a separate history inspection.

### Verifying the pinned .NET SDK

With `--language dotnet`, select `--with sdk-bootstrap` to write `scripts/bootstrap-dotnet.sh` and
`scripts/bootstrap-dotnet.ps1`. Both read the SDK version from `global.json` and check for the exact installed
SDK by default. An exact feature selection needs an existing `global.json` or the `global-json` feature.
The shell script is POSIX `sh`, also runnable with `bash`, and needs `jq`. The PowerShell script needs PowerShell 7
and runs on Windows, macOS and Linux. Both accept the same options:

| Shell | PowerShell | Meaning |
| --- | --- | --- |
| `--install` | `-Install` | Download, verify and install a missing SDK. Without it nothing is downloaded. |
| `--global-json PATH` | `-GlobalJson PATH` | Read the pinned version from `PATH` instead of the repository `global.json`. |
| `--install-dir PATH` | `-InstallDir PATH` | Merge the SDK into the dotnet root `PATH` without replacing any existing file. |
| `--help`, `-h` | `-Help` | Print the usage and exit without checking anything. |

```sh
sh scripts/bootstrap-dotnet.sh
sh scripts/bootstrap-dotnet.sh --install
sh scripts/bootstrap-dotnet.sh --install --global-json global.json --install-dir "$HOME/.dotnet"
pwsh -NoProfile -File scripts/bootstrap-dotnet.ps1 -Install -InstallDir "$HOME/.dotnet"
```

The pinned SDK counts as installed when a `dotnet` on the path lists it, when `--install-dir` is given and holds
`sdk/<version>/dotnet.dll`, or, without `--install-dir`, when the side-by-side host under the repository lists it.

Explicit installation uses Microsoft's release metadata to select the SDK and platform. The metadata must contain
exactly one archive for the runtime identifier, and its URL must equal
`https://builds.dotnet.microsoft.com/dotnet/Sdk/<version>/dotnet-sdk-<version>-<rid>.<tar.gz|zip>`. Both
downloads use HTTPS only, follow no redirect and have a time limit (60 seconds for the metadata, 20 minutes for
the archive). The shell script also caps the transfer size while it runs (16 MiB and 2 GiB); the PowerShell script
checks the size once the transfer ends and discards a larger file. The published SHA-512 is verified before
extraction, and nothing in the archive runs before that. The extracted host must list the pinned version before
anything is installed. `curl`, `sha512sum` or `shasum`, and `tar` or `unzip` are used by the shell script.
Existing SDKs stay in place:

- Without `--install-dir`, the SDK is moved into a new `bin/sharedkernel-dotnet/<version>/<rid>` directory under the
  repository, behind a lock. An existing directory there is never changed. Use the printed host path to select it.
- With `--install-dir`, the verified payload is merged into that dotnet root and a file that exists there, such as
  the `dotnet` host, is kept. Another SDK version can therefore live next to the new one.

The generated scripts are baseline profiles. A .NET application repository can keep its own copies current without
writing them by hand: list `sdk-bootstrap` (shell) and `sdk-bootstrap-powershell` (PowerShell) as `profile` values of
the paths it wants, such as `scripts/ensure-dotnet-sdk.sh`, in its `baseline.files`. `baseline verify` then reports a
missing, outdated or edited copy. The profiles are not enabled in any other generated baseline, and the scripts
locate the repository root from their own location, so they must stay in a directory directly below the root.
[Microsoft .NET release metadata](https://github.com/dotnet/core/blob/main/release-notes/releases-index.json)

### Installing the pinned tools

The profile `tool-bootstrap` writes a POSIX shell script, such as `scripts/bootstrap-tools.sh`, that brings the tools of a
repository to a machine on which only the .NET SDK is installed. It needs `awk`, `curl`, `jq`, `unzip`,
`sha256sum` or `shasum`, and a `dotnet` on the path or in `~/.dotnet` that runs the CI tool. It runs on Linux and macOS:

```sh
sh scripts/bootstrap-tools.sh
sh scripts/bootstrap-tools.sh --install
sh scripts/bootstrap-tools.sh --install --root <directory> --feed <directory> --tool-path <directory>
```

The script reads `.config/sharedkernel-candidate.json`, takes the package of the CI tool from the feed or from the GitHub
release that the pin names, and checks it against its pinned SHA-256 hash before anything in it runs. The CI tool then
runs from a temporary directory as
[`install-candidate-tools`](../SharedKernel.CI.Tool/README.md#install-candidate-tools) with the
`PandaBear.SharedKernel` tools of `.config/dotnet-tools.json`. Without `--install` no tool changes, and the exit code is 0
when every one of them is current and 1 when one differs. A failure exits with 2. `--root` names another directory that holds `.config`, such as the profile of one
machine, `--feed` the directory that keeps the packages, `bin/sharedkernel-feed` by default, and `--tool-path` the
directory of the tools, `~/.dotnet/tools` by default. The script must stay in a directory directly below the repository root.

### Shell, Nix and Dev Containers

`--language shell` sets LF attributes for shell source and Bats files. `--language nix` ignores
Nix build-result links while keeping source and lock files trackable. The .NET-only features
require `--language dotnet`.

Add `--with devcontainer` and pass a caller-selected image reference via `--devcontainer-image`.
The image must use an `@sha256:` digest with 64 lowercase hexadecimal digits. Creation validates
the feature and image together before writing files. The repository owns subsequent changes to
the seeded `.devcontainer/devcontainer.json`. With an exact feature list, select a managed baseline
feature as well.

## Roadmap publication

`automation publish-result` publishes the sealed roadmap maintenance result. The draft pull request's body is
`automation.pullRequestBody` from `roadmap/config.json`, a nonblank string of at most 65536 characters, and the
command fails without it. `init` writes the property and its schema; set the body that the repository's pull
request policy requires, such as an issue reference:

```json
"automation": {
  "pullRequestBody": "Refs #123"
}
```

With `--force`, the command requires `GITHUB_OUTPUT` and `GITHUB_STEP_SUMMARY` before it writes to GitHub. It
succeeds only when GitHub returns the draft pull request's URL, which it appends to `GITHUB_OUTPUT` as
`pull_request_url` and to the step summary.

## Transferred issues and external references

A roadmap item's `id` stays stable when its GitHub issue moves. Existing numeric mappings still use
`roadmap/config.json`'s configured repository. Optional item-level fields identify a different current
location and retain historical aliases:

```json
"integrations": {
  "github": {
    "issue": 18,
    "repository": "owner/shared-library",
    "nodeId": "opaque-current-node-id",
    "previousLocations": [{ "repository": "owner/application", "issue": 457 }],
    "previousNodeIds": ["opaque-previous-node-id"]
  }
}
```

These are schema examples; populate identities from GitHub. Node IDs are opaque references and may
change format; do not decode them. Previous locations and node IDs preserve identity across transfers
and ID migrations. Existing aliases do not create new roadmap items. Creation intent
(`"issue": "create"`) cannot include existing node IDs or historical aliases.

`github reconcile` previews resolved locations, aliases, and snapshot changes without writing.
`github reconcile --force` applies the reconciliation manifest and accepted identity updates atomically.
Transfers preserve roadmap IDs, filenames, local status, priority, and relationships. External mappings
are read-only: `github sync` skips their issue and Project mutations. Parent and blocker links continue
to refer to roadmap IDs across repository boundaries.

Cross-repository blockers use the manifest's optional `externalBlockerEdges` array. Each `blocker` and
`blocked` endpoint records `repository`, `issue`, and `state`; exactly one endpoint belongs to the
configured repository. Local numeric `blockerEdges` remain compatible. External edges come from
explicit GitHub blocker metadata, are bound to the accepted snapshot digest and integrity count, and
map to existing qualified roadmap identities without inventing external items. Intake retains both
`blocks` and `blockedBy` links for mapped endpoints; unresolved endpoints require review before
changing affected relationships.

Missing or inaccessible references produce diagnostics; they do not establish closure or deletion.
Unresolved metadata preserves accepted local relationships rather than erasing them. Review affected
references before applying changes, and use explicit closure approvals for actual closed-item transitions.

Each `closedItemTransitions` entry may carry `"closeReason": "NOT_PLANNED"`, the GitHub close outcome. Planning reads
`stateReason` from GitHub and records the outcome in the plan, so the reviewer sees which closures were not completed;
`apply-plan` writes `closeReason` only when it is `NOT_PLANNED`, and an entry without it means completed. On import, a
`NOT_PLANNED` transition sets the item to `integrations.github.intake.notPlannedStatus`, which must be a configured closed
status (for example `dropped`); import fails when that setting is missing. Other transitions use `closedStatus`.

An approved plan is bound to its repository inputs, not to commit SHAs. `validate-plan` and `apply-plan` accept a newer
default-branch head when the checkout is that head and the digest of `roadmap/config.json`, `roadmap/order.json`, items,
themes, and reconciliation manifests is unchanged; otherwise they fail with the stale-input error. `seal-result` records
the head it was sealed on, and `publish-result` opens the pull request against that head. The workflow must therefore
check out the current default branch for the apply job. The GitHub snapshot read repeats up to three times when only the
default-branch commit moved while it was read.

## Environment

| Variable | Read by |
| --- | --- |
| `GH_TOKEN`, then `GITHUB_TOKEN` | `github` commands and `dependency submit --force`. |
| `FORGEJO_TOKEN` | `github sync-labels --forge <url>`, which requires it with `--force`, and `verify-closing-issue`, which sends it only to `--repository`. |
| `GITHUB_TOKEN` | `automation` steps that call GitHub. |
| `GITHUB_REPOSITORY` | `automation` steps. |
| `GITHUB_RUN_ID` | `automation plan-github`. |
| `ROADMAP_PLAN_DIGEST`, `ROADMAP_ARTIFACT_DIGEST`, `ROADMAP_RESULT_DIGEST` | `automation` steps after planning, as each step requires. |
| `GITHUB_OUTPUT`, `GITHUB_STEP_SUMMARY` | `automation plan-github`, `seal-result`, and `publish-result --force`. |

## Isolated Podman test runs

`run-isolated-podman` is an opt-in wrapper for trusted commands that use the local Podman CLI.
It requires Linux rootless Podman with netavark, overlay storage, and an existing additional image
store. Find the normal rootless overlay store with
`podman --remote=false info --format '{{.Store.GraphRoot}}'` or supply a separately provisioned store.
Podman reads the supplied image store through its read-only `additionalimagestores` configuration.
Each invocation creates its writable graph, runtime, engine state, and networks under its own temporary directory.
On a host that restricts the rootless network helper to the user runtime directory, set
`--runtime-parent "$XDG_RUNTIME_DIR"` while keeping `TMPDIR` on disk. The wrapper creates an
owner-only runtime directory under the supplied existing absolute directory for the runroot,
network configuration, and transient libpod state. The graph, volumes, static libpod state and
the child's temporary path stay under the caller's normal disk-backed temporary location.
The caller's runtime parent is preserved, and the engine checks and cleans up both private roots.
The child inherits the user runtime directory and session bus and receives `ASPIRE_CONTAINER_RUNTIME=podman`.
Microsoft.Testing.Platform creates its named pipes under `TESTINGPLATFORM_PIPE_DIRECTORY`, or under `TMPDIR`
when that is not set, and a socket path longer than the 103-byte Unix domain socket limit stops the test host
before any test runs. When the child environment does not set `TESTINGPLATFORM_PIPE_DIRECTORY`, the wrapper
creates a new owner-only (0700) directory under `--runtime-parent`, or under `/tmp` without one, checks that the
current user owns it, and passes it to the child; the child's `TMPDIR` is unchanged. The wrapper removes the
directory after the child exits, times out, or is canceled, even when engine cleanup fails, and reports a
directory that it had to retain. A caller-supplied `TESTINGPLATFORM_PIPE_DIRECTORY` passes through unchanged and
no directory is created. When the runtime parent is too long for a socket path to fit, the wrapper fails before
the engine starts; use a shorter runtime parent or set `TESTINGPLATFORM_PIPE_DIRECTORY` yourself.
Ambient Docker and Podman endpoint overrides and forge tokens are removed from the child environment.
The rootless network helper defaults to Pasta. On a host where the packaged security policy prevents
Podman from stopping Pasta during teardown, use `--network-helper slirp4netns` if that helper is installed.
Pass `--` before the child executable so the wrapper forwards the remaining arguments verbatim.
The child runs in the current directory and has a default timeout of 1,800 seconds. Use
`--timeout-seconds` to change the timeout. The wrapper captures bounded output and returns the child's exit code.

For an aggregate memory budget with rootless systemd Podman on Linux cgroup v2,
create a caller-owned user slice with finite `memory.max` and `memory.swap.max`.
Launch the wrapper in a scope below that slice and pass the slice name to
`--cgroup-parent-slice`. The child must pass the same name to `--cgroup-parent`
when creating each Podman container. The wrapper verifies the active slice and
the effective limits and ancestry of live private payload and conmon processes
it observes. A run that cannot establish placement fails. Keep one or more
owned containers running long enough to be observed. The caller manages the
slice and supplies its runtime arguments. The `run-with-budget` host and
scratch checks can run alongside placement verification.
[Podman cgroup parent][repo-podman-cgroup-parent] ·
[systemd resource control][repo-systemd-resource-control]

[repo-podman-cgroup-parent]: https://docs.podman.io/en/v5.7.0/markdown/podman-run.1.html#cgroup-parent-path
[repo-systemd-resource-control]: https://www.freedesktop.org/software/systemd/man/latest/systemd.resource-control.html

The default console mode captures up to 8,388,608 characters from each child stream. It stops the
child if either stream exceeds the limit. Redirecting the wrapper's own output keeps this console limit.
For verbose runs, supply an existing caller-owned absolute directory outside the private engine
paths and choose a positive byte limit for each file.

```sh
dotnet repo run-isolated-podman --image-store /absolute/path/to/overlay/store \
    --log-directory /absolute/path/to/test-logs --max-log-bytes 67108864 \
    -- dotnet test --project tests/Example.Tests
```

The wrapper creates new `stdout.log` and `stderr.log` files and copies the child streams as bytes.
Existing files are preserved and a collision fails before the engine starts. Engine diagnostics still
go to the wrapper's standard error. Partial logs survive child failure, timeout, cancellation, or
output overflow. A write failure or a stream that exceeds its byte limit stops the child and cleans
up the verified engine. Reserve space for two files at the chosen limit.

The wrapper verifies engine ownership and DNS before the child starts. After the child exits or is
canceled, it verifies ownership again, removes resources in the private engine, and checks empty
container and network state and healthy DNS. Podman removes writable images from the verified
private store before the wrapper deletes its temporary directory. The shared image store stays
read-only. If the second ownership check or teardown fails, the wrapper
reports the retained private directories and returns a failure. It only removes resources from the
verified private engine. The wrapper allows up to two minutes for cleanup and up to three minutes to
shut down after Ctrl+C or SIGTERM. Tests using a Docker API socket need a separate setup.

When the child runs to its own exit, the wrapper also verifies that the private
engine is quiescent through teardown. A process is owned when its environment
carries the private engine configuration, which every process the child starts
inherits, or when its command line names a private engine path, as conmon and
its cleanup commands do. After removing the engine's resources, the wrapper
waits up to 30 seconds for owned processes to exit. A late call into the private
engine, such as an orchestrator inspecting a container while it shuts down,
would otherwise recreate the graph, runtime and `libpod/alive` paths after their
removal. After deleting the private directories, it checks for a second that
they stay deleted and that no owned process appears. A violation fails the run
like a failed ownership check: the wrapper names each owned process by ID and
command name, reports the retained private directories, and returns 1 unless
the child already failed. Apart from its own `aardvark-dns` daemon, described
below, the wrapper stops nothing, and processes that are not owned, including
other users' processes and the wrapper itself, never count.
Polling cannot see a process that starts and ends between two samples. A run
that is canceled, times out or stops on a guard keeps the existing teardown
without these checks.

Before its DNS check, a completed run also ends its own `aardvark-dns`
daemon if it outlived container teardown. Netavark removes a container's DNS
entries and sends the daemon SIGHUP when the container leaves its network, and
the daemon removes its PID file and exits when a reload finds no configuration,
so it normally ends within a fraction of a second. The wrapper gives it two
seconds to do so, then sends the same SIGHUP when its configuration directory
holds only the PID file, and SIGTERM if it still runs. It signals only daemons
of the current user whose `--config` is this engine's DNS directory, and only
while their start time is unchanged. A daemon that survives fails the run
through the DNS and quiescence checks. Error output names a daemon that had to
be ended.
[netavark aardvark lifecycle][repo-netavark-aardvark] ·
[aardvark-dns reload][repo-aardvark-serve]

[repo-netavark-aardvark]: https://github.com/containers/netavark/blob/v1.16.1/src/dns/aardvark.rs
[repo-aardvark-serve]: https://github.com/containers/aardvark-dns/blob/v1.16.0/src/server/serve.rs

A child that builds code could leave the compiler server (`VBCSCompiler`), an
MSBuild node or the MSBuild server running, and they would count as owned
leftovers. The wrapper therefore sets `UseSharedCompilation=false`,
`MSBUILDDISABLENODEREUSE=1` and `DOTNET_CLI_USE_MSBUILD_SERVER=false` in the
child's environment, over any value the child would inherit, so the command
after `--` needs no `env` prefix. MSBuild reads `UseSharedCompilation` as a
property, so a project or a `-p:UseSharedCompilation=true` argument that sets
it overrides the variable; such a child must end its servers with
`dotnet build-server shutdown` before it exits.
[dotnet build-server][repo-dotnet-build-server]

[repo-dotnet-build-server]: https://learn.microsoft.com/dotnet/core/tools/dotnet-build-server

## Command resource budgets

`run-with-budget` checks the caller's Linux host memory and scratch filesystem before the command starts and
periodically while it runs. Supply existing absolute working and scratch directories and the absolute path for
a new report file. Put `--` before the trusted executable and its literal arguments. The child inherits the
invoking environment and console, with `TMPDIR` set to the selected scratch directory. Tools that ignore
`TMPDIR` need their own scratch configuration. These example floor values belong to the caller.

```sh
scratch=/absolute/path/to/scratch
report=/absolute/path/to/new-budget.json
dotnet repo run-with-budget --working-directory "$PWD" --scratch "$scratch" --report "$report" --minimum-host-memory-mib 8192 --minimum-scratch-mib 16384 --sample-seconds 10 -- dotnet test
```

The required floors use Linux `MemAvailable` and available bytes on the filesystem containing the scratch
directory. The initial and latest samples also report host `Shmem`, scratch filesystem type, and cgroup-v2
headroom where measurable. Opt into `--reject-memory-filesystem` to require a recognized type and reject
`tmpfs` or `ramfs`. A supplied `--minimum-cgroup-headroom-mib` is an independent floor and requires a finite,
readable cap in the current inherited cgroup hierarchy. It uses the smallest remaining `memory.max` minus
`memory.current` among visible finite limits on the standard unified mount. Current usage includes charged
page cache. Without this option, cgroup measurements are diagnostic. The wrapper leaves limits and cgroup placement
to the caller. [Linux cgroup v2 memory controller](https://www.kernel.org/doc/html/v6.10/admin-guide/cgroup-v2.html)

`--maximum-memory-pressure-percent` opts into stopping when host memory PSI `some avg10` is above the chosen
percentage for consecutive observed samples, including preflight. `--pressure-samples` defaults to two. A sample
at or below the pressure limit resets the streak. A required measurement becoming unavailable, a floor crossing,
or caller cancellation stops the owned command. [Linux pressure stall information](https://docs.kernel.org/accounting/psi.html)

The bounded JSON report contains the supplied floors, initial and latest measurements, sample count, child
exit status or guard reason, and cleanup findings. It omits command arguments, environment values, path names,
and child output. A natural exit returns the child's status. A guard refusal, stop, or launch failure returns
125, and observed caller cancellation returns 130. The report distinguishes these outcomes even if a child
uses the same exit code.

After a guard stop, the tool requests termination of the owned process tree and checks the process identities
it could observe. The report records incomplete observation or remaining observed processes. Polling can miss a
resource spike between samples. An inherited cgroup cap applies only while processes stay in that hierarchy, and
the process tree check cannot account for work that detached or was reparented before observation. Configure
separately scoped engine services and containers under their owning lifecycle. To include them in a cgroup
budget, their owner must set the engine's cgroup parent accordingly and retain the host floor.

Use `--cooperative-podman-cleanup` when the guarded command runs
`run-isolated-podman` directly or through a trusted recipe. Both wrappers need to
support the cleanup protocol. The guard creates an owner-only rendezvous in
the writable scratch directory and passes it in the command environment.
Intermediaries that launch the isolated wrapper preserve that environment.
At a guard stop, active private engines have five seconds to acknowledge
cancellation, then up to 140 seconds to complete verified teardown. A later
isolated step sees the stop before opening a workspace. The guard uses its
owned process-tree fallback when these windows expire or no engine has enrolled.

The JSON report keeps the original stop reason and exit status. The additional
`cleanup.isolatedPodmanTeardown` field reports `Completed`, `NoActiveEngine`,
`Retained`, `Unacknowledged`, `TimedOut` or `Unavailable` separately from the
process observation. The guard observes the tree again after teardown. If procfs
shows that the command already exited, the observation taken at the stop stands.
A failed procfs read still marks the observation incomplete. The isolated
wrapper's error output identifies retained workspaces. Keep the caller-owned scope and its hard memory and swap caps in
place through cleanup. The caller retires the scope, slice and scratch after
verifying the owned processes and private runtime paths. An incomplete or
unverified engine teardown retains the rendezvous for diagnosis.

## Limits

- `verify-podman-dns` inspects only local rootless Podman on Linux and fails closed for remote services.
- `verify-text-encoding` checks staged regular files, skips files whose `binary` attribute is set, and
  fails on blobs larger than 64 MiB.
- `verify-gherkin` reads the working-tree content of the regular files in the Git index, skips symbolic links,
  and fails on files larger than 64 MiB. Untracked feature files are not checked, and a tracked file missing from
  the working tree is reported.
- `verify-json` reads the working-tree content of the regular files in the Git index, skips symbolic links
  and submodules, and fails on files larger than 64 MiB. In a sparse checkout, files outside it are
  reported as missing.
- `verify-line-endings` reads the line endings that `git ls-files --eol` reports. Git stores `eol=crlf` text
  with LF in the index, so only the working tree is checked for it. Files missing from the working tree are
  checked only in the index.
- `verify-links` reads the working tree, not the Git index, and fails on files larger than 64 MiB.
- `verify-references` reads the working-tree content of the text files in the Git index, skips symbolic links,
  submodules, and files missing from the working tree, and fails on files larger than 64 MiB.
- `verify-target-frameworks` reads the working-tree content of the regular files in the Git index, skips files it cannot read in command files, and reports a project or props file larger than 4 MiB or another file larger than 16 MiB.
- `verify-msbuild-overrides` reads the working-tree content of the regular files in the Git index and reports an MSBuild
  file that is missing, larger than 4 MiB, or not XML.
- `dependency verify-license-exceptions` reads the working-tree content of the regular `packages.lock.json`
  files in the Git index, and fails on an approval file larger than 1 MiB or a lock file larger than 64 MiB.
- `dependency submit` accepts a snapshot of at most 32 MiB, the size that `dependency snapshot` writes.
- `verify-devcontainer` bootstraps its CLI only on Linux x64 and accepts downloads of at most 256 MiB. A
  container that `devcontainer up` creates before it reports its ID, or that outlives the two-second
  termination timeout after Ctrl+C or SIGTERM, is not removed.

## Exit codes

| Code | Meaning |
| --- | --- |
| 0 | Success, including previews and a healthy or inapplicable Podman state. |
| 1 | Verification failure or drift, a remaining grant for `verify-retired-signer`, a step that `signing` has left, invalid text encoding or JSON, a line-ending, link, Gherkin, or target framework finding, a license exception finding, baseline drift or a baseline conflict (also in a preview), stale or unverifiable Podman DNS state, invalid configuration, a file, Git, or GitHub error, a pull request whose references name no usable issue, a rejected dependency submission, a failed dev container start, command, or CLI bootstrap, a command-line error, or cancellation. |
| 2 | `verify-retired-signer` cannot verify an input, `verify-signer-labels` cannot read its file, `verify-closing-issue` finds no reference or cannot verify the pull request, or a `signing` command refused to run; see [its exit codes](#exit-codes-of-the-signing-commands). |
| 130, 143 | Ctrl+C or SIGTERM during start-up, or the command did not stop within its shutdown window. |

`run-isolated-podman` also returns any nonzero child exit code.

## Security

- Tokens come only from the environment. GitHub transport failures are reported without request details.
- Child processes (Git, Podman, `stat`, Docker, and the Dev Container CLI) start without `GH_TOKEN`, `GITHUB_TOKEN`,
  `FORGEJO_TOKEN`, `GH_ENTERPRISE_TOKEN`, and `GITHUB_ENTERPRISE_TOKEN`.
- Git and Docker start from the first absolute `PATH` entry that holds them, never from the current directory
  or a relative or empty `PATH` entry.
- Except for `signing`, Git starts with `GIT_TERMINAL_PROMPT=0`, without `SSH_ASKPASS` or any inherited `GIT_*` variable, with bounded
  output, and with 30 seconds for each call.
- `signing sign-head` and `signing sign-branch` deliberately use your own Git configuration, signing key, agent and credential
  helper, including settings in `GIT_CONFIG_*` variables. They refuse the settings of the repository that could choose a key,
  trust, a program or the destination, see [What the repository cannot decide](#what-the-repository-cannot-decide), and
  repeat the check before they sign and before they push.
    - Not used, whoever configured it: hook files, also those of your own `core.hooksPath`, a file system monitor, push
      options, replacement objects, grafts, the commit graph, and the fetch of missing objects from a promisor remote. A Git LFS `pre-push` hook does not run either, so push new LFS objects before you sign.
    - Used as you configured it: the signing program, trusted keys, credential helper, SSH command, proxy, `insteadOf` rules,
      and `hook.<name>.command` hooks of Git versions that have them. No filter driver runs.
    - Printed for your review, because the repository can choose them: the push address, the base and its address, the tracking reference, and the committer when the
      repository sets `user.name` or `user.email`. The value of `--review` covers them.
    - Not covered: how `dotnet` finds this tool, so run it from outside the checkout; a message line that is so wide that the terminal
      wraps it; and a process that changes the repository while a run is active, between a check and the step after it.
    - The token variables above are removed also for the push: a credential helper needs a stored login. Other inherited
      `GIT_*` variables, such as `GIT_DIR` of a hook, are removed, and a `GIT_CONFIG_COUNT` of 1000 or more is refused. The push
    address reaches Git in its environment and is never an argument.
- `verify-devcontainer` checks each downloaded archive against the hash pinned in the tool before reading it,
  and extracts only regular files to fixed paths: `bin/node` and the entries under `package/`. Links and
  entries with empty, `.`, or `..` segments fail the bootstrap.
- `verify-closing-issue` sends `FORGEJO_TOKEN` only with requests for `--repository`, follows no redirect, uses no
  proxy, and writes neither the token nor an answer of the forge.
- Without `--force`, `github` commands and `automation publish-result` only read and change nothing in
  GitHub or the checkout; `--force` never skips validation.
- `dependency submit` sends no request and reads no token without `--force`. With it, the command sends
  the snapshot file unchanged and reports only the HTTP status of a rejected request.
- `automation` steps after planning are bound to the reviewed plan digest. `publish-result` requires a
  sealed result with or without `--force`, and its preview reads GitHub only to validate. With `--force`
  it creates Git objects, one new branch, and a draft pull request. When the branch already exists it
  fails and leaves only unreferenced Git objects.
- The `publish-result` preview prints no file contents.
- Output escapes control characters from roadmap and GitHub data.

## Dev container validation

`verify-devcontainer` validates `.devcontainer/devcontainer.json` under the root with the Dev Container CLI:

1. Without `--devcontainer-cli <path>`, it uses `@devcontainers/cli` 0.84.1 on Node.js 24.22.1, cached under
   `TestResults/devcontainer-tools/devcontainers-cli-0.84.1-node-24.22.1`. A missing cache is downloaded from
   `nodejs.org` and `registry.npmjs.org`; the Node.js archive must match the SHA-256 in the release's signed
   `SHASUMS256.txt.asc`, and the CLI tarball the registry's `dist.integrity`, both pinned in the tool.
2. It runs `devcontainer up --workspace-folder <root> --log-level trace`. When `.git` under the root is a file,
   as in a linked worktree, it adds a bind mount of the Git common directory at the same path, so Git works in
   the container.
3. The CLI output appears on standard output as it arrives and is written to `devcontainer-up.log` in the log
   directory, `TestResults/devcontainer-smoke` unless `--log-directory <directory>` names another. The command
   fails when the CLI exits with a non-zero code or its output contains `"outcome":"error"`, even with exit
   code 0.
4. The last `"containerId":"<id>"` on standard output names the container, or, without one there, the last in the
   log. With an ID, `metadata.txt` in the log
   directory records `workspace_folder`, `log_dir`, `devcontainer_cli`, and `container_id`; without one, the
   command fails.
5. Each `--exec <command>` runs in order as `devcontainer exec --workspace-folder <root> bash -lc <command>`, with
   its output on standard output and in `devcontainer-exec-<n>.log`. The first non-zero exit code fails the
   command.
6. Afterwards, also after a failure or cancellation, `docker rm -f <id>` removes the container unless
   `--keep-container` is given. A failed removal is reported and does not change the exit code.

```bash
dotnet repo verify-devcontainer --devcontainer-cli /usr/local/bin/devcontainer --keep-container --root .
```

## Security commands

`security baseline --root <path>` verifies the configured repository document contracts.
`security scan --root <path> --output <directory>` also scans current source with Gitleaks.
See the [security baseline](../../docs/security-baseline.md) for configuration and exit codes.

`security scan-history` scans commits, not current files, with the `gitleaks` of `PATH`:

```sh
repo security scan-history full
repo security scan-history range "$BASE_SHA" "$HEAD_SHA"
repo security scan-history push "$BEFORE_SHA" "$AFTER_SHA" --config ci/gitleaks.toml
```

- `full` selects `HEAD` and every fetched branch, remote-tracking branch and tag, for a scheduled scan.
- `range` selects the commits of a pull request, from its base to its head. `HEAD` must be the head.
- `push` selects the commits between the previous and the new tip. Forty zeros as the previous tip select the whole
  ancestry of a new branch. A previous tip that the checkout does not hold, as after a rewrite, selects all fetched
  history.
- Commit IDs are full lowercase SHA-1 IDs, and the checkout holds the whole history: fetch with depth 0.
- The scanner reads an isolated copy of the verified objects with a reduced environment. It compares a merge with each of
  its parents, so a value that only a merge resolution brings back is found. The `.gitleaksignore` and the
  `gitleaks:allow` comments of the commits do not apply; exceptions belong in the configuration of `--config`.
- A `--config` file inside the work tree belongs to the commits that are scanned: a pull request can change it and so
  allow its own finding. For the job of a pull request, name a file outside the checkout, such as one of the job image,
  or review every change to that file.
- Nothing that Git or the scanner writes is printed, because it can quote file names and matched values. Exit 0 means a
  clean history, 1 a finding, and 2 a selection that names no history or a scan that did not complete.

## NuGet upgrade trials

Use `dependency trial-upgrade` to test a coordinated package change under the repository's pinned .NET SDK.
Select the central file that owns the declarations, including an imported file, with `--props`. Repeat
`--update package@version` for each member of the candidate set. `--remove-pin` removes a single
transitive declaration only when the evaluated solution and tracked file-based apps allow that
declaration to be removed. A file-based app can use its nearest central file or an imported version.

```sh
repo dependency trial-upgrade --props eng/Versions.props --remove-pin Contoso.Driver.Core --update Contoso.Driver.PostgreSql@2.0.0 --update Contoso.Driver.Hosting@2.0.0 --plan TestResults/nuget-upgrade.patch
```

Use `--propose` with `--remove-pin` to ask the SDK for updates of the direct owners of the pin.
Add `--coordinate <package>` for each additional direct package in a coupled family.
The report lists the selected direct IDs and shows the SDK's chosen versions in the verified graph.
The SDK chooses the highest version available for each selected ID from the configured package sources.
Use exact `--update` versions when you need a different compatible set.

```sh
repo dependency trial-upgrade --props eng/Versions.props --remove-pin Contoso.Driver.Core --propose --coordinate Contoso.Driver.Hosting --plan TestResults/nuget-proposal.patch
```

The trial snapshots the current revision and tracked working changes into a disposable checkout. For a mapped
repository-relative feed that is absent from Git, pass its directory to `--copy-local-source`. The trial copies
its package archives to the same relative location and uses the repository's existing `NuGet.Config`. Other
untracked files stay in the source checkout.

Locked baseline restore, candidate restore and locked candidate restore cover all evaluated projects, including
projects that intentionally keep no lock file. The trial restores tracked file-based apps in the disposable
checkout and includes their resolved dependencies in the report. It withholds the patch when their restore
evidence is incomplete or when they reference other MSBuild projects. Each app uses its tracked lock or
a separate scratch lock when repository settings enable locking without a tracked file. Add `--build` for a Release solution build or `--test` for the
Release build and full tests. The JSON report has the restore comparison, SDK diagnostics, verification outcomes
and the patch digest. Where removing a pin would lower or leave an unconfirmed version floor, the report shows
the projects and targets where the graph changed. The trial writes a report and withholds the patch.

Use `--vulnerable` to find a minimum upgrade for reported advisories. The search includes directly
affected packages and direct owners of transitive dependency paths. Use `--coordinate <package>` for
other direct members of a coupled family. Each considered owner must have one literal version
declaration in the selected `--props` file. The search considers upgrades above every current direct
resolution. It considers stable releases unless a scope already resolves a prerelease.

The search orders exact sets by the number of changed direct declarations, then the case-insensitive
sequence of package IDs, then ascending NuGet versions in that order. It evaluates at most 12 owners,
512 relevant versions per owner and 32 sets. Each attempt starts from the same tracked state, performs
fresh restore under the original audit policy, and verifies the selected versions and locked restore.
The trial keeps the strict baseline result when advisory errors require a diagnostic warning-only
restore to read the initial graph. The final candidate uses the original severities and suppressions.

A successful earlier set proves the minimum only within the listed owners and eligible releases.
Missing or ambiguous source data, an indeterminate earlier restore, or a search limit produces
`minimumUnproven` with evidence and no patch. A source availability diagnostic prevents a minimum claim
even if the repository allows the restore to report it as a warning. The report separates unavailable or partial package
metadata from an exhaustive set that cannot resolve the advisories. Use explicit `--update` versions
to verify another reviewed set when a complete automatic proposal is unavailable.

The trial builds a managed metadata resolver in a temporary directory using the checkout's selected
.NET 10 or 11 SDK. The resolver uses that SDK's NuGet settings, package source mappings and
noninteractive credential providers. The tool's packaged and NativeAOT builds carry the resolver
sources and use the installed SDK at runtime. Before release, run the mapped audit trial on Windows
alongside the hosted package and NativeAOT consumption checks.

Review the JSON and the patch, then verify and apply it with Git. Use a fresh output path for the next trial.

```sh
git apply --check TestResults/nuget-upgrade.patch
git apply TestResults/nuget-upgrade.patch
```

## Offline dependency snapshots

Generate a GitHub dependency-submission snapshot from the exact clean reviewed commit, without restoring,
loading, or downloading its packages:

```sh
dotnet repo dependency snapshot --root /path/to/reviewed-checkout --sha <commit-sha> --ref refs/heads/main --job <run-id> --correlator solution-nuget --output TestResults/dependency-snapshot.json
```

The command reads the committed Git tree and blobs at the reviewed SHA, rather than trusting working-tree
files or Git's status cache. It inventories every project in the root's unique `.slnx` and requires its
committed `packages.lock.json` in the supported version 1 or 2 layout, except for the projects that
`lockExemptProjects` in `.config/sharedkernel-repo.json` lists (see [Lock-exempt projects](#lock-exempt-projects)). Git lazy fetching and replacement
objects are disabled for these reads. Input blobs are limited to 8 MiB each and 64 MiB in aggregate.
Snapshot JSON is limited to 32 MiB; the budget is checked while writing package nodes and edges,
before an amplified graph can be published.

Snapshots contain only genuine NuGet package URLs. Every framework, exact resolved version, direct/transitive
classification, and package edge is retained. Local Project nodes are connectors: any package dependency
through them is expanded to its real package targets, without inventing external project packages.
Centrally pinned transitive packages remain indirect. Project cycles are rejected, traversal is iterative,
and dependency expansion is limited to one million edge visits. Package scope is conservatively `runtime`
because lockfiles do not encode development-only asset usage.

A lock file section for a runtime, such as `net11.0/linux-x64`, lists only the packages that the runtime adds or changes.
Its manifest also contains the packages of the plain framework section, so it describes the complete graph of that runtime.

Missing committed locks, unresolved edges, ambiguous names, unsupported node kinds or lock versions,
dirty/mislabeled commits, and unsafe output paths fail before publication. Existing output is not overwritten.
The command itself performs no network calls. One source-built tool can inspect both historical base and
current head checkouts, so retired releases are unnecessary for dependency review. Actual application builds
still require the current candidate's artifacts.

### Compare evaluated restores

Run an audited locked restore in each checkout using its pinned SDK and configured package sources.
Pass the two checkouts to the comparison command.

```sh
repo dependency compare-restore --root /path/to/baseline --candidate /path/to/candidate --output TestResults/restore-graph.json
```

The command asks each selected SDK to evaluate the solution's restore inputs and compares them
with the restored assets and successful restore cache. It reports stale or missing evidence per
project and exits with status 1 if any project is unavailable. The comparison includes projects
whose evaluated settings disable lock files, plus separate target entries for runtime identifiers.
Tracked file-based C# apps with build or dependency directives appear under their source paths.
When their current assets are missing or outside the checkout, the report marks that app's graph
unavailable and the command returns status 1. The comparison uses SDK project evaluation and existing restore assets.
The report includes both Git revisions, dirty flags, SDK versions, and package additions,
removals, or changes to versions, requested dependencies, content hashes, classifications,
and selected asset paths. To record build and test outcomes, pass an existing CI execution
manifest from `ci run` as `--baseline-verification` or `--candidate-verification`.
Each manifest must match the exact clean checkout and is resolved inside that checkout.
The report retains the named validation slices and their restore, build, and test outcomes.
Use a fresh output path inside the baseline checkout.

### Inspect a transitive pin

After locked restore, inspect a package before trying to update or remove its central pin.

```sh
repo dependency inspect-pin --package Microsoft.Extensions.Logging
```

The report names the checkout revision, SDK, and each project, framework, and RID selecting the
package. It includes direct, central transitive, or transitive classification and whether the project
uses a lock file. The SDK dependency tree identifies which direct packages and project references
requested it. The command leaves package declarations and lock files untouched and returns status 1
when a restored project or its SDK path report is unavailable.
For tracked file-based apps, the SDK evaluates their requested direct packages and names the
file that defines each central version. That declaration can come from an imported props file
or a nearer `Directory.Packages.props`. File-app declarations in this report describe requests.
The SDK dependency tree describes resolved solution projects.

`dependency submit` sends the snapshot to GitHub's dependency submission API:

```sh
dotnet repo dependency submit --snapshot TestResults/dependency-snapshot.json --repository owner/repository --force
```

The snapshot must be a JSON object, and `--repository` must name `owner/name`. With `--force`, the command
posts the file unchanged to `https://api.github.com/repos/<owner>/<name>/dependency-graph/snapshots` with the
token from `GH_TOKEN`, then `GITHUB_TOKEN`; a workflow token needs `contents: write`. A response other than
2xx, or a result of `INVALID`, fails the command.

## Native GitHub subissue links

`github link-subissue --repository owner/repository --parent 10 --child 20` validates the repository
name and positive issue numbers and previews the intended relationship without network access or
credentials. It requires no roadmap or consumer configuration.

Add `--force` to resolve both existing issues, check the child's current parent, create the native
link using the child's numeric REST identity, and verify its parent afterward. An already matching
relationship succeeds without a write. A different parent is rejected; `--force` never reparents.
The command supports issues in one repository on github.com; pull requests are rejected.

Forced linking reads `GH_TOKEN`, then `GITHUB_TOKEN`, and requires access to both issues with Issues
write permission for mutation. It does not invoke `gh` or extract credentials from another process.
Supply the token through the existing environment authentication flow; never pass it as an argument.
Requests go only to api.github.com, do not follow redirects, and bound issue responses to 1 MiB and
the complete operation to 30 seconds. Cancellation is propagated. Errors report status codes without
echoing remote response bodies or transport details.

A successful POST followed by failed verification, or cancellation/transport failure during a write,
may have changed the remote relationship; inspect the child before retrying. Writes are not automatically
retried. A 422 response is accepted only
when a readback proves that a concurrent request created the exact requested link. Exit code 0
means previewed, already linked, or linked and verified; validation, API, verification, and timeout
failures exit 1. No package publication or consumer package adoption is performed by this command.

The API contract follows [GitHub's subissue REST documentation](https://docs.github.com/en/rest/issues/sub-issues).
