# Consumer recipe: bootstrap and CI

One way for an application repository to build against SharedKernel on a developer machine and in CI. It joins pieces
that other documents describe in full and links each of them. A consumer takes SharedKernel in one of two ways:

| Way | When | Packages come from | Lock files |
| --- | --- | --- | --- |
| [Pinned candidate](#pinned-candidate) | A published candidate holds everything the application needs. | The release of the candidate, checked against the SHA-256 hashes of the committed pin. | Committed, restored in locked mode. |
| [Development feed](#development-feed) | The application needs library changes that no candidate holds yet. | `pack-dev`, from a SharedKernel checkout at a commit the consumer names. | Written again after every pack. |

Use the pinned candidate whenever one fits: only it gives a locked restore, the reusable validation and mutation
workflows, and packages that a reviewer can check against a hash. Move from the development feed to a candidate as soon
as one holds the changes.

A new repository of libraries gets these files from the
[library pack](../../tools/SharedKernel.RepoConfig.Tool/README.md#a-library-repository).

## Files both ways need

- `global.json` pins the SDK version and roll-forward policy that SharedKernel's `global.json` pins at the revision in
  use. The consumer builds SharedKernel's tools with its own SDK, and staging refuses a pin whose SDK differs.
- `NuGet.Config` names the local feed and maps the SharedKernel packages to it, and every other package to its source:

  ```xml
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="sharedkernel-local" value=".local/sharedkernel-feed" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
    <packageSource key="sharedkernel-local">
      <package pattern="PandaBear.SharedKernel.*" />
    </packageSource>
  </packageSourceMapping>
  ```

- `Directory.Packages.props` holds one SharedKernel version for every `PandaBear.SharedKernel.*` package, and
  `.config/dotnet-tools.json` lists the SharedKernel tools (`ci`, `repo`, and others as needed) at that version.
- `.gitignore` excludes `.local/`.
- `.config/sharedkernel-ci.json` and `.config/sharedkernel-repo.json` configure the `ci` and `repo` tools, as the
  [CI tool guide](../../tools/SharedKernel.CI.Tool/README.md) and the
  [repo tool guide](../../tools/SharedKernel.RepoConfig.Tool/README.md) describe.

## Pinned candidate

The consumer commits `.config/sharedkernel-candidate.json`, the `candidate.json` of a release: the library revision, the
package version, the SHA-256 hash of each package, and as `libraryRepository` the `owner/name` whose release holds them.
Candidates built before that member existed do not have it.

### On a developer machine

On Linux x64, download the prebuilt tool files of the release, check them against the committed hash, and stage with
their `ci`; no SharedKernel checkout is needed.
[Staging with the prebuilt tool](../command-line-tools.md#staging-with-the-prebuilt-tool) lists the commands. Elsewhere,
[build the tool from source](../command-line-tools.md#building-the-tool-from-source) at the pinned revision. Then:

```sh
dotnet tool restore
dotnet restore <solution> --locked-mode
```

To move to a newer candidate, run
[`ci adopt-candidate`](../command-line-tools.md#moving-to-another-candidate): it replaces the pin, stages the packages,
sets the version in `Directory.Packages.props` and `.config/dotnet-tools.json`, and regenerates the lock files.

### In CI

Reference every SharedKernel workflow and action by one full commit SHA, the `libraryRevision` of the pin, and move both
together. The [reusable workflows](reusable-workflows.md) stage the candidate themselves when the caller sets
`stage-candidate: true`:

```yaml
name: CI
on:
  pull_request:
  push:
    branches: [main]
  workflow_dispatch:
permissions:
  contents: read
concurrency:
  group: ci-${{ github.event.pull_request.number || github.ref }}
  cancel-in-progress: ${{ github.event_name == 'pull_request' }}
jobs:
  selection:
    name: Selection
    permissions:
      contents: read
    uses: danigutsch/PandaBear.SharedKernel/.github/workflows/ci-selection-reusable.yml@<full-sha>
    with:
      source-repository: danigutsch/PandaBear.SharedKernel
      source-ref: <full-sha>
      stage-candidate: true
  validate:
    name: Validate
    needs: selection
    permissions:
      contents: read
    uses: danigutsch/PandaBear.SharedKernel/.github/workflows/ci-reusable.yml@<full-sha>
    with:
      source-repository: danigutsch/PandaBear.SharedKernel
      source-ref: <full-sha>
      stage-candidate: true
      build-required: ${{ needs.selection.outputs.build_required }}
      full-validation: ${{ needs.selection.outputs.full_validation }}
      matrix: ${{ needs.selection.outputs.matrix }}
      base-sha: ${{ needs.selection.outputs.base_sha }}
      tool-artifact-id: ${{ needs.selection.outputs.ci_tool_artifact_id }}
```

[Validation](reusable-workflows.md#validation) lists the jobs and the other inputs, such as `prepare-script` for a step
that only this repository needs. A required check reads the `result` job, `Validate / <called job name>`.

A job of the consumer's own uses the two composite actions directly. `setup-dotnet-tool` installs the SDK of the
consumer's `global.json`; `stage-candidate` writes the feed and exports `SHAREDKERNEL_SOURCE`, the checkout of the pinned
source, and `SHAREDKERNEL_PACKAGE_VERSION`:

```yaml
jobs:
  package:
    name: Package
    runs-on: ubuntu-latest
    timeout-minutes: 30
    permissions:
      contents: read
    steps:
      - uses: actions/checkout@de0fac2e4500dabe0009e67214ff5f5447ce83dd # v6.0.2
        with:
          persist-credentials: false
      - uses: danigutsch/PandaBear.SharedKernel/.github/actions/setup-dotnet-tool@<full-sha>
      - uses: danigutsch/PandaBear.SharedKernel/.github/actions/stage-candidate@<full-sha>
      - name: Restore and build
        shell: bash
        run: |
          dotnet tool restore
          dotnet restore <solution> --locked-mode
          dotnet build <solution> -c Release --no-restore
```

`stage-candidate` needs `bash`, `git`, and `jq` on the runner. It keeps the staged feed in `actions/cache` and checks
every restored package against the pin again, as
[Caching a staged candidate feed](reusable-workflows.md#caching-a-staged-candidate-feed) explains.

## Development feed

`pack-dev` of the [release tool](../../tools/SharedKernel.Versioning.Tool/README.md#local-development-packs) packs
projects from a SharedKernel working tree into the local feed. The packages are not a candidate: nothing checks their
API, and no manifest records them.

The consumer picks a version of its own, such as `0.1.0-dev.<application>`, and uses it in `Directory.Packages.props` and
`.config/dotnet-tools.json`. NuGet caches a package by id and version, so a version of its own keeps the development
packages of another repository on the same machine apart.

### On a developer machine

From the root of the consumer, with a SharedKernel checkout beside it, name each SharedKernel project that the
application references and each tool that `.config/dotnet-tools.json` lists, by project name:

```sh
dotnet run --project ../PandaBear.SharedKernel/tools/SharedKernel.Versioning.Tool -c Release -- \
  pack-dev --feed "$PWD/.local/sharedkernel-feed" --version 0.1.0-dev.<application> \
  --repo-root ../PandaBear.SharedKernel SharedKernel.Results SharedKernel.CI.Tool SharedKernel.RepoConfig.Tool
dotnet tool restore
dotnet restore <solution> --force-evaluate
```

`pack-dev` packs the project-reference dependencies of the named projects when the feed lacks them and removes each
repacked package from the NuGet global packages folder. A repack changes the package hashes, so `--force-evaluate` writes
the lock files again; `--locked-mode` fails after a repack. Run the three commands again after every SharedKernel change
that the application needs.

### In CI

A job checks SharedKernel out at one full commit SHA and runs the same three commands. Keep that SHA in one place and
use it for the reusable workflows as well:

```yaml
jobs:
  validate:
    name: Validate
    runs-on: ubuntu-latest
    timeout-minutes: 45
    permissions:
      contents: read
    steps:
      - uses: actions/checkout@de0fac2e4500dabe0009e67214ff5f5447ce83dd # v6.0.2
        with:
          persist-credentials: false
      - uses: actions/checkout@de0fac2e4500dabe0009e67214ff5f5447ce83dd # v6.0.2
        with:
          repository: danigutsch/PandaBear.SharedKernel
          ref: <full-sha>
          path: sharedkernel
          persist-credentials: false
      - uses: danigutsch/PandaBear.SharedKernel/.github/actions/setup-dotnet-tool@<full-sha>
      - name: Pack SharedKernel and restore
        shell: bash
        run: |
          dotnet run --project sharedkernel/tools/SharedKernel.Versioning.Tool -c Release -- \
            pack-dev --feed "$GITHUB_WORKSPACE/.local/sharedkernel-feed" --version 0.1.0-dev.<application> \
            --repo-root sharedkernel SharedKernel.Results SharedKernel.CI.Tool SharedKernel.RepoConfig.Tool
          dotnet tool restore
          dotnet restore <solution> --force-evaluate
      - name: Build, check the format, and test
        shell: bash
        run: |
          dotnet build <solution> -c Release --no-restore
          dotnet format <solution> --verify-no-changes --no-restore
          dotnet test --solution <solution> -c Release --no-build
```

Limits of this way:

- The restore rewrites the lock files, so the job cannot prove that the committed ones are current, and a step that needs
  a clean tree, such as `ci coverage verify`, first runs `git restore -- ':(glob)**/packages.lock.json'`.
- `ci-selection-reusable.yml`, `ci-reusable.yml` and `mutation-reusable.yml` restore the application themselves and find
  no feed, so they do not fit. The job runs `dotnet tool run ci -- run-mutation-tests --root .` itself.
- The workflows that build only a tool from the SharedKernel source fit either way: PR Metadata, CI rerun, rerun of
  cancelled duplicates, Actionlint, and the secret scan.

Add `sharedkernel/` to `.gitignore`, and pass `--manifest sharedkernel/.github/action-pins.json` to
`repo verify-action-pins`, as [Pinned third-party actions](reusable-workflows.md#pinned-third-party-actions) describes.

## Browsers

A test project that references Playwright needs its browsers once per machine and per Playwright version. After the
build:

```sh
dotnet tool run ci -- install-playwright --project tests/<project>/<project>.csproj --browser chromium --with-dependencies
```

The command needs PowerShell (`pwsh`). Leave `--with-dependencies` out where the operating system packages are present
or cannot be installed, and add `--only-shell` for tests that never run headed. In `ci-reusable.yml` a slice names the
project and its browsers in `slices[].playwright` of `.config/sharedkernel-ci.json`, and the test job installs them.

## Developer certificate

A test that starts an HTTPS endpoint needs a trusted ASP.NET Core development certificate. This stays a step of the
consumer, in its own job or in the `prepare-script` of `ci-reusable.yml`:

```sh
# Exit code 4 means that some store did not take the certificate; a runner has no browser store.
dotnet dev-certs https --trust || [[ $? == 4 ]]
echo "SSL_CERT_DIR=$HOME/.aspnet/dev-certs/trust:/etc/ssl/certs" >> "$GITHUB_ENV"
```

## Test projects

The [repository baseline](../../tools/SharedKernel.RepoConfig.Tool/README.md#repository-baseline) writes the files that
give every test project the same runner and coverage filters. Add three entries to `baseline.files` of
`.config/sharedkernel-repo.json` and run `dotnet tool run repo -- baseline apply --force`:

```json
{ "path": "tests/Directory.Build.props", "profile": "msbuild-entry-props" },
{ "path": "tests/msbuild/10-tests.props", "profile": "test-props" },
{ "path": "tests/testconfig.json", "profile": "test-config" }
```

An application that already has the first or the last file moves its own settings out first and sets `overwriteExisting`
on that entry for one run. What only the application knows goes into a file of its own, which the baseline does not
touch, `tests/msbuild/50-tests.props`, with the root namespace of the application in place of `Example`:

```xml
<Project>
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TestingPlatformCommandLineArguments>$(TestingPlatformCommandLineArguments) --coverlet-include "[Example.*]*"</TestingPlatformCommandLineArguments>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="coverlet.MTP" PrivateAssets="all" />
    <PackageReference Include="xunit.v3.mtp-v2" />
    <PackageReference Include="PandaBear.SharedKernel.Testing.Analyzers" PrivateAssets="all" />
    <PackageReference Include="PandaBear.SharedKernel.Testing.Assertions" />
    <PackageReference Include="PandaBear.SharedKernel.Testing.Xunit" />
  </ItemGroup>
</Project>
```

`dotnet ci select` asks MSBuild which projects are test projects, so the project files need not repeat the package. A project
below `tests/` that holds no tests, such as a library of fixtures or a service host, removes it with
`<PackageReference Remove="xunit.v3.mtp-v2" />`.

List `tests/testconfig.json` and `*.props` under `selection.fullValidation` of `.config/sharedkernel-ci.json`, so a change
to either runs every test project.

## Secret scan

Either way of taking SharedKernel calls `secret-scan-reusable.yml`, which builds only the repo tool from the SharedKernel
source. The consumer needs the files of the [security baseline](../security-baseline.md), which the scan verifies first.

```yaml
name: Secret scan
on:
  pull_request:
  push:
    branches: [main]
  schedule:
    - cron: '23 4 * * *'
  workflow_dispatch:
permissions:
  contents: read
concurrency:
  group: secret-scan-${{ github.event.pull_request.number || github.ref }}
  cancel-in-progress: ${{ github.event_name == 'pull_request' }}
jobs:
  secret-scan:
    name: Secret scan
    permissions:
      contents: read
      security-events: write
    uses: danigutsch/PandaBear.SharedKernel/.github/workflows/secret-scan-reusable.yml@<full-sha>
    with:
      source-repository: danigutsch/PandaBear.SharedKernel
      source-ref: <full-sha>
```

A repository without code scanning adds `publish-sarif: false` and still grants `security-events: write`.
[Secret scan](reusable-workflows.md#secret-scan) lists the inputs and explains both.

## Mutation tests

A consumer with a pinned candidate calls `mutation-reusable.yml` from a schedule and on demand, never from a pull
request:

```yaml
name: Mutation tests
on:
  schedule:
    - cron: '17 4 * * 1'
  workflow_dispatch:
permissions:
  contents: read
concurrency:
  group: mutation-${{ github.ref }}
  cancel-in-progress: false
jobs:
  mutation:
    name: Mutation
    permissions:
      contents: read
    uses: danigutsch/PandaBear.SharedKernel/.github/workflows/mutation-reusable.yml@<full-sha>
    with:
      source-repository: danigutsch/PandaBear.SharedKernel
      source-ref: <full-sha>
      stage-candidate: true
      timeout-minutes: 90
```

[Mutation tests](reusable-workflows.md#mutation-tests) lists the inputs and
[what the caller provides](reusable-workflows.md#what-a-caller-of-the-mutation-workflow-provides).

## Checking the workflows

`repo verify-action-pins` and `ci verify-workflows` check the consumer's workflow files with the tools of the same
SharedKernel revision. Replace every `<full-sha>` above with that revision: a tag or a branch fails the check.
SharedKernel is a first-party repository of its own pin manifest, so its references need the full SHA and no version
comment; every other action keeps the SHA and the version comment of the manifest.
