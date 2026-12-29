# Reusable workflows and actions

SharedKernel publishes generic CI pieces that its own workflows and consumer repositories call. A consumer
references each piece by full commit SHA of this repository, never by branch or tag, and bumps the SHA like a
dependency: review the diff of the piece, then update every reference together. A reusable piece never receives
secrets implicitly, and a called workflow cannot widen the permissions its caller grants.

Application policy stays in the caller: triggers, concurrency groups, the slices and selection rules of
`.config/sharedkernel-ci.json`, and license allow-list values.

The [consumer recipe](consumer-recipe.md) puts the pieces together for an application repository: local bootstrap, CI
against a pinned candidate or a pinned commit, browsers, the secret scan, and mutation tests.

## PR Metadata

`.github/workflows/pr-metadata-reusable.yml` runs the CI tool's `verify-commit-message --event` on a pull request
event, so the squash header and breaking-change footers follow one definition.

| Input | Default | Meaning |
| --- | --- | --- |
| `runner` | `ubuntu-latest` | Runner label of the job. |
| `source-repository` | empty | Repository that holds the CI tool source. Empty builds the tool from the calling repository, as SharedKernel does. A consumer sets `danigutsch/PandaBear.SharedKernel`. |
| `source-ref` | empty | Full 40-character lowercase commit SHA of the tool source. Required when `source-repository` is set; the job fails otherwise. |

The job has `contents: read` and receives no secrets. The tool is built from a cone sparse checkout of `.github`,
`src`, and `tools` at the source revision, which needs no list of the libraries the tool references, in locked restore
mode with the SDK of that checkout's `global.json`.

The caller owns the trigger and the concurrency group, because a called workflow cannot share the caller's concurrency
group without deadlocking. It does not start on `labeled`: a required check
[reads only the newest run of a workflow](https://docs.github.com/en/pull-requests/how-tos/merge-and-close-pull-requests/troubleshooting-required-status-checks)
on a commit, so a run that a label starts and skips leaves the check expected. The [CI rerun](#ci-rerun) workflow owns
the `ci:rerun` label. Copy this contract:

```yaml
name: PR Metadata
on:
  pull_request:
    types: [opened, edited, synchronize, reopened]
permissions:
  contents: read
concurrency:
  group: pr-metadata-${{ github.event.pull_request.number }}
  cancel-in-progress: true
jobs:
  metadata:
    name: PR Metadata
    permissions:
      contents: read
    uses: danigutsch/PandaBear.SharedKernel/.github/workflows/pr-metadata-reusable.yml@<full-sha>
    with:
      runner: ${{ vars.CI_UBUNTU_RUNNER }}
      source-repository: danigutsch/PandaBear.SharedKernel
      source-ref: <full-sha>
```

GitHub names the check `<caller job name> / <called job name>`, so the check is `PR Metadata / Validate squash
header`. A branch ruleset that requires the old `PR Metadata` check name must be updated when a caller adopts the
workflow.

SharedKernel's own `.github/workflows/pr-metadata.yml` is this caller with a local `uses:` path.

## CI rerun

Adding the `ci:rerun` label to a pull request runs its required checks again on the same commit.
`.github/workflows/ci-rerun-reusable.yml` reruns, as a whole, the newest `pull_request` run of each named workflow on the
head commit with the CI tool's `rerun-pull-request-runs`, whose
[README section](../../tools/SharedKernel.CI.Tool/README.md#rerun-pull-request-runs) lists the rules. A rerun is a new attempt
of the same run, so it stays the newest run of its workflow and the required check reads it.

| Input | Default | Meaning |
| --- | --- | --- |
| `workflows` | required | Names of the workflows that own the required checks, one per line, as their `name` keys spell them. The calling workflow is not one of them. |
| `runner` | `ubuntu-latest` | Runner label of the job. |
| `source-repository`, `source-ref` | empty | CI tool source, as for PR Metadata. |

Without `source-ref` the job builds the tool from the base commit of the pull request, so the token that may rerun
runs never reaches code or dependencies that the pull request changes.

The caller starts only on `labeled` and names the workflows:

```yaml
name: CI rerun
on:
  pull_request:
    types: [labeled]
permissions: {}
jobs:
  rerun:
    name: Rerun pull request runs
    permissions:
      actions: write
      contents: read
    uses: danigutsch/PandaBear.SharedKernel/.github/workflows/ci-rerun-reusable.yml@<full-sha>
    with:
      runner: ${{ vars.CI_UBUNTU_RUNNER }}
      source-repository: danigutsch/PandaBear.SharedKernel
      source-ref: <full-sha>
      workflows: |
        PR Metadata
        <validation workflow name>
```

The job is skipped, and takes no runner, unless the label is `ci:rerun` and the head branch is in the same repository, so
any other label, such as the ones Dependabot adds, starts nothing. A pull request of a fork gets a read-only token from the
`pull_request` event and is excluded; close and reopen it to run its checks again. Remove the label and add it again for
another attempt. The job fails and names the workflow when a workflow has no `pull_request` run on the head commit; the
runs it found are rerun first. A run that is still in progress is left to finish.

The validation workflows themselves do not list `labeled` in their `types`, and need no label expression in a job name,
an `if`, or a concurrency group. Do not require the check of this workflow in a ruleset: it reports only for label
events.

SharedKernel's own `.github/workflows/ci-rerun.yml` is this caller with a local `uses:` path.

## Rerun cancelled duplicates

One push can start two `pull_request` runs of a workflow on the same commit, for example the push of a stack of pull requests.
Their concurrency group cancels one of them, and
[GitHub does not guarantee the order](https://docs.github.com/en/actions/how-tos/write-workflows/choose-when-workflows-run/control-workflow-concurrency).
When the newest run is the cancelled one, the required check stays cancelled although the other run succeeded.

`.github/workflows/rerun-cancelled-reusable.yml` reruns such a run as a whole with the CI tool's `rerun-cancelled-run`, whose
[README section](../../tools/SharedKernel.CI.Tool/README.md#rerun-cancelled-run) lists the conditions. It takes the inputs of the
PR Metadata workflow: `runner`, `source-repository`, and `source-ref`. The caller names the workflows to watch, by their `name`:

```yaml
name: Rerun cancelled duplicates
on:
  workflow_run:
    workflows: [PR Metadata, <validation workflow name>]
    types: [completed]
permissions: {}
jobs:
  rerun:
    name: Rerun cancelled duplicate
    permissions:
      actions: write
      contents: read
      pull-requests: read
    uses: danigutsch/PandaBear.SharedKernel/.github/workflows/rerun-cancelled-reusable.yml@<full-sha>
    with:
      runner: ${{ vars.CI_UBUNTU_RUNNER }}
      source-repository: danigutsch/PandaBear.SharedKernel
      source-ref: <full-sha>
```

The job is skipped, and takes no runner, unless the completed run is a cancelled `pull_request` run of a branch of the same
repository. A run that a newer commit superseded starts the job, which then leaves that run cancelled.

A [`workflow_run`](https://docs.github.com/en/actions/reference/workflows-and-actions/events-that-trigger-workflows#workflow_run) event can write
even when a pull request caused it, so the job runs only trusted code. GitHub takes the workflow from the default branch, and
starts it only once the file is there. The job checks out the tool from the default branch or from `source-ref`, never a pull
request, downloads no artifact, and passes only the number of the run to the tool. Keep it that way: do not add a checkout of
`github.event.workflow_run.head_sha`. A rerun
[keeps the commit and the privileges of the original run](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/re-run-workflows-and-jobs).

SharedKernel's own `.github/workflows/rerun-cancelled.yml` is this caller with a local `uses:` path.

## .NET toolchain setup

`.github/actions/setup-dotnet-tool` is the one composite action that sets up the SDK and builds a repository-owned
CLI. It runs `actions/setup-dotnet` with `global-json-file` and the NuGet cache keyed by the lock files, then, when `project` is set,
`dotnet restore <project> --locked-mode` and `dotnet build <project> -c Release --no-restore`. A stale lock file fails
the restore; nothing relaxes it. Steps use `bash`, so the action runs on Linux, macOS, and Windows runners.

| Input | Default | Meaning |
| --- | --- | --- |
| `project` | empty | Tool project to restore and build, relative to `working-directory`. When empty, the action only sets up the SDK. |
| `global-json-file` | `global.json` | Path of the `global.json` that pins the SDK, relative to the workspace. |
| `working-directory` | `.` | Directory, relative to the workspace, from which the project is restored and built. |
| `cache-dependency-path` | `**/packages.lock.json` | Glob of the lock files that key the NuGet cache, relative to the workspace. |
| `cache` | `true` | Whether to restore and save the NuGet cache. Set `false` in a job that restores no package: the packages folder does not exist there, and saving it after a cache miss fails the job. |

The defaults suit a repository that builds its own tool from its root. The PR Metadata workflow
calls it from the checked-out tool source (`./tool-source/.github/actions/setup-dotnet-tool`, from the checkout of
the tool source) and passes `working-directory: tool-source`.

A consumer wrapper calls the action by pinned SHA after it checked out the pinned SharedKernel source, or by local
path from that checkout, and passes its own `project`, `global-json-file`, and `working-directory`. Candidate staging,
local tool restore, `NUGET_PACKAGES`, and developer certificate trust stay in the consumer wrapper.

## Pinned third-party actions

`.github/action-pins.json` is the one manifest of approved third-party Actions. Each entry names the
`owner/repository`, the full 40-character commit SHA, and the release that SHA belongs to. `firstParty` lists
repositories, such as this one, that need a full SHA but no manifest entry or version comment. The optional
`checkoutPaths` lists the directories that a job may fill with a second checkout and then run actions from.

```json
{ "repository": "actions/checkout", "sha": "de0fac2e4500dabe0009e67214ff5f5447ce83dd", "version": "v6.0.2" }
```

Every external `uses:` reference in `.github/workflows` and `.github/actions` pins that SHA and repeats the version as
its trailing comment (`uses: actions/checkout@<sha> # v6.0.2`). Tags and branches fail, whatever they name.
`dotnet repo verify-action-pins` checks this and runs in the build job of the validation workflow:

```sh
dotnet run --project tools/SharedKernel.RepoConfig.Tool -c Release -- verify-action-pins
dotnet run --project tools/SharedKernel.RepoConfig.Tool -c Release -- verify-action-pins --manifest <path>
```

A consumer builds the tool from its pinned SharedKernel revision and passes `--manifest` with the manifest of that
same revision (add `.github` to the `src` and `tools` cone of that checkout, because cone mode takes directories, not single files), so both
repositories fail on the same drift. The check lists the file, line, and reason for each violation. It reads each file as YAML, so a reference is checked
however the step writes it, and a file that is not valid YAML is a violation. The version comment must follow the
reference on the same line. A root without `.github/workflows` is an error.

The same check covers the two other ways a job reaches code:

- A local reference names a file that the check read: for a step, a directory under `./.github/actions/` with an
  `action.yml` or `action.yaml`; for a job, a workflow file under `./.github/workflows/`. Such a step reference is
  refused when an earlier `actions/checkout` step of the job can put other content there: one with a `path` at, above
  or below the action, with a `path` given by an expression, or without `path` but with `repository`. A checkout of
  the workspace root with only a `ref` is not judged. A step may also name an action
  below a second checkout, such as `./tool-source/.github/actions/<name>`, when all of this holds:
    - the manifest lists the directory in `checkoutPaths`;
    - an earlier step of the same job is an `actions/checkout` with that directory as its literal `with.path`;
    - that step has no `continue-on-error`, and no `if` or the same `if` as the step that uses the action;
    - no later checkout before the use fills the workspace root, that directory, the directory of the action, a
      directory above or below it, or a directory given by an expression;
    - the step that uses the action has no `if` that calls a status function (`always()`, `failure()`,
      `cancelled()`, `success()`), so it does not run when the checkout failed;
    - the reference has no empty, `.` or `..` segment.

  A `checkoutPaths` entry is a relative directory outside `.github` and `.git`. It must not be a directory that the
  repository itself tracks. The check does not read the second checkout and does not judge its `repository` or `ref`,
  it compares an `if` as text, and it does not follow what a `run` step, another action or a symbolic link in a
  checked-out tree does to the directory: whoever adds a directory to `checkoutPaths` reviews which revision the
  workflows check out there, that a shared condition cannot change between the two steps, and that nothing else
  writes into the directory.
- A Docker action under `.github/actions` names its image as `docker://<registry>/<name>:<tag>@sha256:<64 hex>`. A
  `Dockerfile` fails, because it is built when the job runs and nothing pins its base image.

[`ci verify-workflows`](../../tools/SharedKernel.CI.Tool/README.md#verify-job-image-and-action-pins) checks the job
images of the same files and the actions of Forgejo workflows.

An action that only a consumer uses must be added to this repository's manifest first; a consumer has no manifest of its own, so an unlisted action fails its check until then.

To add or change a pin, review the action as the [pin-update review](pin-update-review.md) describes, edit the manifest,
and update every reference in the same change. Do not edit a workflow alone: the check fails on any disagreement. When
SharedKernel bumps a pin, each consumer takes the bump with its next SharedKernel revision pin, then updates its own
references to the new SHA and version comment.

### Caching a staged candidate feed

`actions/cache` is approved for one use: keeping the output directory of `stage-candidate` between jobs and runs, so a
job does not download every package of a prerelease again. Use the package version, or a hash of the committed pin, in
the key, and still run `stage-candidate` after the restore. It treats the restored directory as untrusted: it checks
every package against the SHA-256 of the pin, downloads only what is missing and refuses a package that differs, so a
tampered cache fails the job instead of entering the build. The packages are public; never put a credential or other
private data in a cached path, because any pull request can read the caches of its base branch.

## Actionlint and dependency review

All of these take `runner` (default `ubuntu-latest`), declare `permissions` per job, and receive no secrets. SARIF and
`security-events: write` stay with the caller; none of these workflows requests them.

### `actionlint-reusable.yml`

Job `actionlint` (`contents: read`) checks out, optionally installs shellcheck, and installs actionlint from its release.
By default it runs `actionlint -color` across the repository.

| Input | Default | Meaning |
| --- | --- | --- |
| `runner` | `ubuntu-latest` | Runner label; the job installs Linux x64 binaries. |
| `actionlint-version` | `1.7.9` | Release without the leading `v`. |
| `actionlint-sha256` | empty | SHA-256 of the linux_amd64 archive. Empty verifies against the release checksum file. |
| `install-shellcheck` | `true` | Install shellcheck with apt. |
| `changed-workflows-on-pull-request` | `false` | Build the CI tool from the checked-out SharedKernel source and lint changed workflows on pull requests. |

The caller owns its triggers and path filters. SharedKernel's `actionlint.yml` passes the archive SHA-256 and opts in to
[`ci verify-workflows`](../../tools/SharedKernel.CI.Tool/README.md#lint-workflow-changes) on pull requests.
It lints the checked-out copies of changed workflows and skips deleted workflows. An unavailable Git comparison
or changes to a shared action or Actionlint configuration trigger full lint. Main pushes, the nightly schedule,
and manual runs also use full lint. Consumers can run the same lint command using the pinned CI tool.

### `dependency-snapshot-reusable.yml`

Job `snapshot` (`contents: write`, which the calling job must grant) builds the RepoConfig tool, generates a snapshot
from the committed lock files of `target` (projects listed in `lockExemptProjects` of `.config/sharedkernel-repo.json` need none) and submits it. Inputs: `runner`, `target` (`base` or `head`, required),
`correlator` (required), `source-repository`, `source-ref` (a full SHA, required when `source-repository` is set).
It uploads the `dependency-snapshot-<target>` artifact.

### `dependency-review-reusable.yml`

Job `review` (`contents: read`) fails unless `plan-result` is `success` and `snapshot-result` is `success` or
`skipped`, then runs `actions/dependency-review-action` when `review-required` is `true`.

| Input | Default | Meaning |
| --- | --- | --- |
| `runner` | `ubuntu-latest` | Runner label. |
| `review-required` | `'true'` | Caller's decision, for example from a plan job. |
| `plan-result` | required | `needs.<plan>.result` of the caller. |
| `snapshot-result` | required | `needs.<snapshots>.result` of the caller. |
| `allow-licenses` | required | Comma-separated SPDX identifiers. |
| `fail-on-severity` | `moderate` | Lowest failing vulnerability severity. |
| `verify-license-exceptions` | `false` | Verify the `licenseExceptions` approval and pass its packages as allow-dependencies-licenses. |
| `source-repository`, `source-ref` | empty | RepoConfig tool source, as for PR Metadata; needed only with `verify-license-exceptions`. |

The caller keeps the triggers, concurrency, the job `if` and `needs`, the plan job (change
selection), the license values, and any evidence handling. Callers read `needs.<job>.result` and pass it in because a
called workflow cannot see the caller's jobs. As with PR Metadata, check names become `<caller job> / <called job>`.

### Caller obligations for snapshots

The snapshot workflow does not guard its own trigger. The caller's job must run it only for trusted events: pushes,
manual runs, and pull requests whose head repository is the calling repository and whose actor is not
`dependabot[bot]`, because forks and Dependabot receive a read-only token and cannot submit snapshots. Grant
`contents: write` on that calling job only.

SharedKernel does not run dependency review itself, because dependency submission is not available for this repository.
A repository adopting the snapshot and review workflows needs the Dependency graph enabled (Settings, Advanced Security)
and dependency submission available before the caller can pass.

## Mutation tests

`mutation-reusable.yml` runs `dotnet ci run-mutation-tests` for the calling repository: every Stryker.NET config of `mutation.configFiles`
in its `.config/sharedkernel-ci.json`, or the one that `config` names, or one `shard` of it. A whole run ends with
`dotnet ci verify-mutation-score`, which writes the scores to the job summary and fails the job when a config is below its
`mutation.minimumScores` entry; a config below its Stryker break threshold also fails it. A caller that runs shards as a matrix lists
them with `dotnet ci plan-mutation-tests` and runs `verify-mutation-score` over the downloaded reports of all of them. The job
uploads `StrykerOutput/**/reports` as the `mutation-reports` artifact. A full run takes far longer than a pull request should wait, so call
it from a `schedule` and a `workflow_dispatch` trigger, and run one config locally while working on its tests.

| Input | Default | Purpose |
| --- | --- | --- |
| `runner` | `ubuntu-latest` | Runner label of the job. |
| `source-repository`, `source-ref` | empty | CI tool source, as for PR Metadata. |
| `config` | empty | Run only this entry of `mutation.configFiles`. |
| `shard` | empty | Run only this shard of `config`, as `index/count` from `plan-mutation-tests`. |
| `stage-candidate` | `false` | Stage the candidate that `.config/sharedkernel-candidate.json` pins before the run, for a repository that restores SharedKernel packages from it, and run the tool built from the pinned revision. Set `source-ref` to that revision. |
| `timeout-minutes` | `30` | Time limit of the job. |
| `artifact-name` | `mutation-reports` | Name of the artifact that holds the reports. A caller that runs the workflow as a matrix gives each job its own name, because two jobs of one run cannot upload an artifact of the same name. |

### What a caller of the mutation workflow provides

The job has `contents: read` and receives no secrets. It needs a Linux runner with `bash` and `git`, and `jq` when it stages a
candidate. The calling repository provides:

- `.config/sharedkernel-ci.json` with `mutation.strykerVersion` and `mutation.configFiles`, each entry a Stryker.NET config
  beside its test project, as [`run-mutation-tests`](../../tools/SharedKernel.CI.Tool/README.md#run-mutation-tests) describes.
  `mutation.minimumScores` is optional.
- A `NuGet.Config` whose sources serve `dotnet-stryker` and every package of the mutated projects on a clean runner. A
  repository that restores SharedKernel packages from a local feed commits `.config/sharedkernel-candidate.json`, maps
  `PandaBear.SharedKernel.*` to `.local/sharedkernel-feed`, and sets `stage-candidate: true`. A repository that packs
  SharedKernel from a checkout with `pack-dev` has no such feed in this job and runs `run-mutation-tests` in a job of its own.
- A `global.json` that accepts the SDK of the tool source. The job installs the SDK that the `global.json` of `source-ref`
  pins, and no other.
- No directory named `tool-source` at its root: the job checks the tool source out there.
- Test projects that need nothing but the SDK. The job trusts no development certificate, starts no service, and installs
  no browser, so list the configs of unit and component tests.

The job finds the reports of every config under `**/StrykerOutput/**/reports`. The check of the calling workflow is named
`<caller job name> / Mutation tests`. The [consumer recipe](consumer-recipe.md#mutation-tests) holds a caller to copy.

## Secret scan

`secret-scan-reusable.yml` scans the calling repository with the reviewed Gitleaks binary of the `setup-security-scanner` action.
Job `secret-scan` (`contents: read`) checks out the head commit of the event with its whole history, beside the tool source and not
around it, so only the files of the caller are scanned. It runs two scans:

- `repo security scan` verifies the [security baseline](../security-baseline.md) and scans the current files. Its SARIF report is
  uploaded as the `gitleaks-sarif` artifact.
- `repo security scan-history` scans commits, so a secret that a later commit removed is still found: the commits of a pull
  request, the commits of a push, and all fetched history for a `schedule`, `workflow_dispatch` or any other event. The
  `.gitleaksignore` file and `gitleaks:allow` comments do not apply to it; an exception belongs in the file of `history-config`.

Job `publish-sarif` (`security-events: write`) uploads the report of the current files to code scanning, only for events that run
trusted code. The caller grants `security-events: write` to the calling job even with `publish-sarif` off: GitHub checks the
permissions that a called job asks for before it evaluates the condition of the job.

| Input | Default | Purpose |
| --- | --- | --- |
| `runner` | `ubuntu-latest` | Runner label of the jobs. The scanner installer supports Linux x64. |
| `source-repository`, `source-ref` | empty | Repository tool source, as for PR Metadata. |
| `category` | `gitleaks` | Code scanning category of the uploaded report. |
| `publish-sarif` | `true` | Publish the report to code scanning. Turn it off in a repository without code scanning, such as a private repository on a free plan, where the upload is refused. |
| `scan-history` | `true` | Run the history scan. |
| `history-config` | empty | Gitleaks configuration file of the history scan, relative to the repository root. A pull request can change this file, so review every change to it. |

## Validation

Two workflows validate a change. `ci-selection-reusable.yml` runs `dotnet ci resolve-base` and `dotnet ci select` for the event:
it compares a pull request with the first parent of its merge commit, a push with the commit before it and a merge group with its
base, and selects every project for a scheduled or manual run. It uploads the selection as the `selection-and-reasons` artifact
and the compiled CI tool as a second artifact, so the tool is built once for a run. Selection asks MSBuild which projects are test
projects, so the job also installs the SDK that `global.json` of the calling repository pins. Its outputs are `build_required`,
`full_validation`, `matrix`, `candidate_required`, `base_sha` and `ci_tool_artifact_id`.

`ci-reusable.yml` takes those outputs and runs these jobs in parallel:

| Job | Runs | Does |
| --- | --- | --- |
| `tests` | Once for each entry of `matrix`, when a build is required: a slice, or one shard of a slice that `slices[].shardSeconds` splits. | Runs `prepare-script`, then `dotnet ci run --slice` with the shard and coverage, and retains the evidence as `validation-<id>-evidence`. The coverage check reads the reports of every job, so a line that only a slice on another runner reaches counts as covered. Its conditions are those of the one report that covers the most: a condition whose halves are reached on different runners stays partly covered. |
| `build` | When a build is required. | Restores the solution in locked mode and builds it in Release, or the quality or affected build filter of a selective run. Records symbol evidence for a pull request or a merge group, then runs `post-build-script`. |
| `metrics` | When a build is required and `metrics-script` is set. | Restores the solution in locked mode, builds it or the affected build filter in Release without analyzers, runs `metrics-script` and retains `TestResults/code-metrics`. It runs beside `build`, which reports the diagnostics. |
| `format` | When a build is required. | Runs `dotnet ci verify-format` on a selective run and `dotnet format --verify-no-changes` on the solution otherwise, without a build: an analyzer that is a project reference does not run here, and the `build` job reports its diagnostics as errors. |
| `coverage` | For a pull request or a merge group, after `tests` and `build` succeed. | Runs `dotnet ci coverage verify` on the evidence of the test jobs and the symbols of the build job. It builds nothing. |
| `result` | Always. | Fails unless every job above has the result that the selection calls for. |

The caller checks the result of the called workflow and nothing inside it. A change that needs no build skips every job but
`result`. Selection is its own workflow because a job that depends on a called workflow waits for all of its jobs: a caller's own
jobs, such as a package candidate, depend on the selection and start with the tests.

| Input of `ci-selection-reusable.yml` | Default | Purpose |
| --- | --- | --- |
| `runner` | `ubuntu-latest` | Runner label of the job. |
| `source-repository`, `source-ref` | empty | CI tool source, as for PR Metadata. |
| `stage-candidate` | `false` | Stage the candidate that `.config/sharedkernel-candidate.json` pins, and use the tool built from the pinned revision. |
| `candidate-excluded-source` | empty | Glob of changed sources that never require a package candidate. |

| Input of `ci-reusable.yml` | Default | Purpose |
| --- | --- | --- |
| `runner` | `ubuntu-latest` | Runner label of every job. A test job of a slice with `slices[].runner` runs on that runner instead. |
| `slice-runners` | `[]` | JSON array of the runner labels that `slices[].runner` may name. The configuration belongs to the tested revision, so this input of the caller bounds the runners that a change can reach; a slice with another label fails its job. |
| `source-repository`, `source-ref` | empty | Source of the setup actions, as for PR Metadata. |
| `stage-candidate` | `false` | Stage the pinned candidate before each restore. |
| `build-required`, `full-validation`, `matrix`, `base-sha`, `tool-artifact-id` | required | The outputs of the selection with the same names. |
| `host-capabilities` | empty | `REQUIRE_HOST_CAPABILITIES` of the test jobs. A slice with `slices[].runner` gets none. |
| `require-browser-tests` | `false` | Fail a browser test that cannot start its browser. |
| `playwright-dependencies` | `true` | Install the operating system dependencies of the Playwright browsers; `false` for a runner image that holds them. |
| `prepare-script` | empty | Bash script of the calling repository that a test job runs before its slice, with the slice name in `SLICE`. |
| `post-build-script` | empty | Bash script of the calling repository that the build job runs after the build, with `FULL_VALIDATION` set and the output of the restore in `TestResults/restore.log`. |
| `metrics-script` | empty | Bash script of the calling repository that the metrics job runs after a build without analyzers, with `FULL_VALIDATION` set, for a check that needs compiled projects and no diagnostics. |
| `test-timeout-minutes` | `40` | Time limit of one test job. |

The two scripts hold the steps that only one repository needs and that must run inside a job: a tool a slice needs on the runner,
or a check that reads the build output. Every job checks the setup actions out into `tool-source`, which holds the
`.github` and `scripts` folders of the tool source and stays until the job ends, because the setup action still reads it then. The
job lists the folder in `.git/info/exclude`, so the working tree of the calling repository stays clean.

```yaml
jobs:
  selection:
    uses: danigutsch/PandaBear.SharedKernel/.github/workflows/ci-selection-reusable.yml@<sha>
    with:
      source-repository: danigutsch/PandaBear.SharedKernel
      source-ref: <sha>
  validate:
    needs: selection
    uses: danigutsch/PandaBear.SharedKernel/.github/workflows/ci-reusable.yml@<sha>
    with:
      source-repository: danigutsch/PandaBear.SharedKernel
      source-ref: <sha>
      build-required: ${{ needs.selection.outputs.build_required }}
      full-validation: ${{ needs.selection.outputs.full_validation }}
      matrix: ${{ needs.selection.outputs.matrix }}
      base-sha: ${{ needs.selection.outputs.base_sha }}
      tool-artifact-id: ${{ needs.selection.outputs.ci_tool_artifact_id }}
```
