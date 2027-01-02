# SharedKernel CI tool

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

`dotnet ci` selects the test projects affected by a change, as the repository's `.config/sharedkernel-ci.json`
configures, writes a solution filter for each CI test slice, runs the selected test projects of one or more slices
through one solution filter with the slices' services running around the tests, checks the changed projects without a Unix
domain socket for a sandbox that refuses them, generates OpenAPI documents, installs
Playwright browsers, verifies the coverage of changed code, stages pinned package candidates in a local feed, moves a consuming repository to a published candidate, packs
the packages of a candidate into the one archive that a release publishes beside them, packs the files of a built tool
with their hashes and verifies a download of them, deletes
GitHub or Forgejo prereleases older than the newest few while keeping protected versions and every tag, verifies Conventional Commit messages in pull request events and git commit message files, verifies the job image and action pins of workflow files, runs Stryker.NET mutation tests in automatically sized shards, checks their scores, tells a workflow when the tree of a push to a Forgejo repository already passed, and records the measured test time of each test project for the shards of a slice.

The tool is a command-line wrapper over the
[`PandaBear.SharedKernel.CI`](../../src/SharedKernel/SharedKernel.CI/README.md) engine and its
[GitHub](../../src/SharedKernel/SharedKernel.CI.GitHub/README.md) and
[Forgejo](../../src/SharedKernel/SharedKernel.CI.Forgejo/README.md) providers; a host other than this tool can call the
same operations.

## Prerequisites

Git and the .NET SDK pinned in `global.json`. `select` reads `.config/sharedkernel-ci.json` and the solution it names in a
Git checkout, and `run` reads the configuration and the plan that `select` wrote; `openapi` reads the configuration;
`verify-format` reads the plan in the same checkout after its solution or affected filter has been restored;
`verify-workflows` reads the workflow files and then starts Actionlint; with `--no-lint` it needs neither Git, the SDK nor Actionlint;
`local-check` reads the configuration in a Git work tree and runs `git`, `dotnet`, and the built test executables, and needs no socket;
`coverage` reads the configuration in a Git checkout; `coverage verify` also needs the history of `--base`;
`install-playwright`, and `run --install-playwright`, need PowerShell (`pwsh`);
`run` for a slice with a `service` starts the service's project with `dotnet run`, so it needs whatever that project
needs, such as a container runtime;
`stage-candidate` needs no SDK or Git when the prebuilt tool runs it; with `--library-root` it reads a clean SharedKernel
checkout; with `--repository` and `--forge github` it needs HTTPS access to `github.com` and
`release-assets.githubusercontent.com`, or with the address of a Forgejo instance as `--forge`, to that instance; `adopt-candidate` needs Git, the
SDK, that access, HTTPS access to `raw.githubusercontent.com`, and the NuGet sources of the repository;
`install-candidate-tools` needs the SDK and, with `--repository`, the access of `stage-candidate`;
`update-image-pin` needs Git and a work tree; `publish-image` needs Git, `podman` with a login to the registry or the
login options of the command, and
whatever the rehearsal starts; `fetch-image-inputs` needs HTTPS access to the address it is given;
`upload-generic-package` needs HTTPS access to the Forgejo instance and a token in `FORGEJO_TOKEN` that may write the
packages of the owner; `prune-prereleases` needs, with `--forge github`, HTTPS
access to `api.github.com` and, to delete, a token in `GH_TOKEN` or `GITHUB_TOKEN` that may write the repository's
contents, or with the address of a Forgejo instance as `--forge`, access to that instance and, to delete, a token in `FORGEJO_TOKEN`;
`rerun-cancelled-run` needs HTTPS access to `api.github.com` and a token in `GH_TOKEN` or `GITHUB_TOKEN` that may write
the repository's actions and read its pull requests; `rerun-pull-request-runs` needs the same access and a token that may
write the repository's actions; `find-green-tree` needs Git, a checkout that holds the parents of its
commit, and HTTPS access to the Forgejo instance, with a token in `FORGEJO_TOKEN` when the repository is not public;
`verify-commit-message` reads only its event or message file;
`run-mutation-tests` reads the configuration and, until the configured `dotnet-stryker` is installed, needs a NuGet
source, as the root's `NuGet.Config` names it, that serves the `dotnet-stryker` package.

## Installation

Install a validated candidate as a local tool from the feed that holds it, such as the folder that
`dotnet ci stage-candidate` stages a candidate in. Add the feed to `NuGet.Config` and map
`PandaBear.SharedKernel.*` to it. Map every other package, for example `*`, to the existing source, because
a package without a mapping does not restore once source mapping is enabled. With the SDK pinned in
`global.json`, `dotnet tool install` rejects `--add-source` when package source mapping is enabled.

```text
dotnet tool install PandaBear.SharedKernel.CI.Tool --version <validated-candidate-version>
dotnet tool run ci -- verify-commit-message --file <commit-message-file>
```

.NET tools run in full trust. Install only from trusted manifests and package sources.

A job that runs before a candidate is staged has no feed to install from. On Linux x64 it runs the prebuilt `ci`
executable of a release, which needs no .NET SDK: [Stage with the prebuilt tool](#stage-with-the-prebuilt-tool) gives
the steps. On other platforms the tool builds from a cone sparse checkout of `src` and `tools` at the SharedKernel
revision. Its package dependencies are
System.CommandLine and YamlDotNet. In this repository, run the project
without installing it:

```sh
dotnet run --project tools/SharedKernel.CI.Tool -c Release -- select --base <object-id>
dotnet run --project tools/SharedKernel.CI.Tool -c Release -- verify-format
dotnet run --project tools/SharedKernel.CI.Tool -c Release -- run --slice <name>
dotnet run --project tools/SharedKernel.CI.Tool -c Release -- openapi refresh --target <name>
dotnet run --project tools/SharedKernel.CI.Tool -c Release -- install-playwright --project <test-project> --browser chromium --with-dependencies
dotnet run --project tools/SharedKernel.CI.Tool -c Release -- stage-candidate --pin <candidate.json> --library-root . --output <feed> --repository danigutsch/PandaBear.SharedKernel --forge github
dotnet run --project tools/SharedKernel.CI.Tool -c Release -- prune-prereleases --repository danigutsch/PandaBear.SharedKernel --forge github --keep 3
dotnet run --project tools/SharedKernel.CI.Tool -c Release -- verify-commit-message --event <event.json>
dotnet run --project tools/SharedKernel.CI.Tool -c Release -- run-mutation-tests
```

`resolve-base` resolves the revision that `select --base` compares with, from the event name (`pull_request`, `push` or
`merge_group`), the push before commit and the merge group base, and writes `base_sha` to `--github-output`. Any other event
resolves to an empty revision, which selects every test project. `write-run-manifest` writes the JSON manifest of one run
(workflow, run, attempt, event, commit, optional pull request head, the `build_required` selection output and each job with
its result) to `--output`; repeat `--job <job>=<result>` for every job.

Package ID: `PandaBear.SharedKernel.CI.Tool`. C# namespace: `SharedKernel.CI.Tool`. Assembly/project identity:
`SharedKernel.CI.Tool`. Source is public; registry publication remains deferred, and nothing here implies
availability on nuget.org.

## Usage

`--help` lists each command's options. `--root` defaults to the current directory, and a relative root resolves from
that directory. An empty value is a command-line error. A missing directory fails with
`--root is not an existing directory: <path>`.

Relative paths in `select`, `verify-format`, `run`, `install-playwright`, `coverage`, `stage-candidate`,
`adopt-candidate`, `install-candidate-tools`, `update-image-pin`, `publish-image`, `find-green-tree`, and
`verify-workflows` resolve from the repository root. Relative `--event` and `--file` paths resolve from the current
directory. A command line that starts with `[diagram]` prints how it parses. An invalid command line exits 1.

### Verify formatting for a change

Run `dotnet ci select --base <object-id>` from either forge checkout. A selective comparison writes
`affected.build.slnf` with the affected non-test projects and selected test projects, plus `changed-paths.nul` with
the changed paths. Restore the affected filter, then run `dotnet ci verify-format`. The command compares the plan
revision and path list to the checkout, preserves filenames with spaces, and omits files that were deleted.
When selection requests full validation, or a changed path matches a `selection.fullBuild` pattern, restore the full
solution and the verifier formats against that solution.
`dotnet ci verify-format --report TestResults/format` requests the formatter's JSON report when it runs.

### Verify job image and action pins

`dotnet ci verify-workflows` first reads every `*.yml` and `*.yaml` file of `.github/workflows`, of `.forgejo/workflows`
and `.gitea/workflows` with their subdirectories, of the `--workflows` directory when it names another one, and every
`action.yml` and `action.yaml` under `.forgejo/actions` and `.gitea/actions`. This check starts no process and sends no
request, so the prebuilt `ci` runs it without an SDK. `--no-lint` ends the command after it, for a job image that
carries no Actionlint:

```sh
ci verify-workflows --no-lint
```

- Every job `container:` image and every `services:` image is the literal
  `<registry>/<name>:<tag>@sha256:<64 hex>`. The registry is a host name with a dot or a port, or `localhost`, so a
  Docker Hub image is written as `docker.io/library/<name>`. A `container:` or a service without an image is refused.
- An image that an expression supplies is refused, whether it reads `vars`, `env` or anything else. The one exception is
  a plain `${{ matrix.<key> }}` or `${{ matrix.<key>.<field> }}`: every value that the job's `strategy.matrix` lists
  for the key, and every `include` entry that sets it, must itself be such a literal, and each is checked at its own
  line. Every `include` entry must set the key, because an entry that matches no listed combination adds a job, and
  that job would start without an image.
- In a file under `.forgejo` or `.gitea`, every `uses:` of a step, of a job that calls a reusable workflow, and of a
  composite action step is `https://<host>/<owner>/<repository>@<40-hex commit>` with the release as a comment on the
  same line, such as `# v4`. A local reference must name a file that this check read: for a step, a directory under
  `./.forgejo/actions/` or `./.gitea/actions/` that holds `action.yml` or `action.yaml`; for a job that calls a
  reusable workflow, a workflow file under `./.forgejo/workflows/` or `./.gitea/workflows/`, written without a
  revision. Any other local reference is refused.
- The actions of the files under `.github`, with their local references and Docker action images, are checked by
  [`repo verify-action-pins`](../SharedKernel.RepoConfig.Tool/README.md#usage), which reads them with the same YAML
  reader and adds the pin manifest. This command checks only the job images of those files.
- An action under `.forgejo` or `.gitea` with `runs.image` names it as `docker://` followed by the literal image. A Dockerfile is refused, because
  its base image is not read. An action without a `runs` mapping, and a Docker action without an image, are refused.
- A key that differs from a checked key only in case, such as `Container` or a matrix key `Image` beside
  `${{ matrix.image }}`, is refused, because a runner that ignores case would read a field this check does not. A
  checked key that carries a tag, such as `!!str uses`, is refused, because it can stand beside the plain key.
- A file is refused when the check cannot read it as written: invalid YAML, a symbolic link, more than 1 MiB, nesting
  deeper than 64 levels, a line break other than LF or CRLF anywhere in the file, a comment or a quoted value
  included, or a YAML merge key (`<<`) that supplies the fields of a
  job, container, service, matrix or step. A linked directory under the Forgejo and Gitea directories is refused too.
  Aliases and flow style are read like block style.

The literal in the workflow file is the only record of an image pin; no manifest lists images. Each problem is one line
`<path>:<line>: <message>` on standard error, the command exits 2, and Actionlint does not start. Nothing checked is an
error: a root with no workflow directory, workflow directories without a workflow file, and a `--workflows` directory
that does not exist or holds no workflow file.

A job without `container:` runs in the image that the runner label names. That image is pinned in the runner's
registration, which this check does not read.

### Publish a job image

`dotnet ci publish-image` takes the checked-out commit to a published job image with `podman` and ends at the push. It
changes no workflow file and no variable; [`update-image-pin`](#update-a-job-image-pin) writes the reference it prints
into the workflow files.

```sh
ci publish-image --commit "$(git rev-parse HEAD)" --recipe ci/image --inputs ~/image-inputs \
  --image registry.example/team/ci:2.0.0 --source https://forge.example/team/repository \
  -- dotnet run --file tests/Image.cs -- '{image}'
```

The steps run in this order, and a step that fails ends the command, so nothing after it starts:

1. The command refuses a commit that is not the one checked out and a work tree with changes or untracked files.
2. It takes the `--recipe` directory from the commit, not from the work tree, so a file that Git ignores is not built.
   The directory holds `Containerfile` and `SHA256SUMS`, and only regular files. Each file of the build context must
   hash to the blob that the commit names, read without replacement objects, so a filter, a line-ending conversion or
   an export attribute of the repository cannot change what is built. A file is readable by all, and executable when
   the commit marks it so.
3. `SHA256SUMS` lists each further input as `<SHA-256>  <relative path>`. The command copies each from `--inputs` to
   the same path of the build context, hashes the copy and makes it readable by all. A missing file, another hash, a
   path outside the context and a path that the recipe already holds are refused.
4. `podman build` runs with `--network=none --pull=never --layers=false --timestamp=0` and without a tag. The image
   carries the commit as `org.opencontainers.image.revision` and `--source` as `org.opencontainers.image.source`.
   `--source` is an https address without user information, query and fragment, because the label is published.
5. The rehearsal is the program and arguments after the first `--`, started in the root. The program is a name on
   `PATH` or an absolute path. `{image}` in an argument stands for the ID of the image that was built; a rehearsal
   that does not name it is a command-line error.
6. `podman push` sends that image ID to `--image`, `podman pull` reads it back by the digest the push reported, and the
   command compares the ID of the registry's copy with the one that was rehearsed.

Standard output receives one line, `<registry>/<name>:<tag>@sha256:<digest>`, only after the last step. The output of
`podman` and of the rehearsal goes to standard error. The build context lives in a temporary directory of the current
user and is removed afterwards.

Without login options the command reads no credential: `podman` uses the login that the operator already has. With
`--registry-user <user>` and `--registry-password-variable <NAME>`, which go together, the login lasts for this run and
`podman login` is not needed:

```sh
<command that prints the password> | dotnet secrets run --value-stdin --variable REGISTRY_PASSWORD -- /usr/bin/dotnet \
  ci publish-image --registry-user publisher --registry-password-variable REGISTRY_PASSWORD --commit ...
```

- The password is the value of the environment variable `<NAME>`: 1 to 4096 characters without control characters, so
  without a line end. A variable that is not set, is empty or holds another value ends the command with exit 2 before
  anything is built, and the message names the variable, never the value.
- The command removes the variable from its own environment before it starts a program, so `git`, `podman` and the
  rehearsal do not inherit it. The value is never an argument and never part of the output.
  This keeps the value out of what a program is handed, not away from the account: on Linux a program of the same
  user can still read the environment that this command and its callers were started with, so rehearse only with a
  program that you trust with the password.
- After the rehearsal the command writes the login for the repository of `--image`, and for nothing else, to a file
  that only the current user can read, in its temporary directory. `podman push` and `podman pull` get the file with
  `--authfile`. The file is removed after the read back, also when the push or the read back fails or the command
  is interrupted or asked to end. A command that is killed, or whose terminal closes, cannot remove it: delete the
  `ci-publish-image-*` directory in the temporary directory then.
- Standard error names the source of the login: the user and the variable, or the login that `podman` already has.
- The file is on disk in plaintext for the time of the push and the read back, as the file of `podman login` is for as
  long as the login lasts. Point `TMPDIR` at a directory in memory when that matters.

The options are arguments only, the rehearsal is one command, and `podman` is the only container engine.

What the command does not prove, so the review of the recipe has to:

- It does not read the `Containerfile`. With `--pull=never` a `FROM <name>:<tag>` and a `COPY --from=<image>` take
  whatever the operator's local store holds under that name, so name base images by digest or copy them in as inputs.
  `--network=none` covers `RUN` steps; an `ADD <url>` and a `RUN --network` or `RUN --mount=type=cache` are not held
  back by it.
- The read-back proves that the registry serves a manifest with the pushed digest whose image ID is the rehearsed one.
  `podman` reuses layers it already holds, so it does not prove that the registry can serve every layer to a machine
  that has none.
- A step that fails after the push leaves the tag in the registry, and no reference is printed. Push the next attempt
  under a new tag.
- A file under `--inputs` must be a regular file; the command does not guard against a pipe or a device there.

### Keep the inputs of a job image in one archive

`publish-image` reads its inputs from a directory, and `SHA256SUMS` names their hashes, not where they come from. Some
inputs, such as distribution packages at exact versions, leave their upstream archive once a newer version replaces
them, so a directory on one machine can be the only source for building the same image again. Two commands move the
inputs to an address that the repository pins, and a third uploads the archive to a Forgejo instance.

```sh
ci pack-image-inputs --checksums ci/image/SHA256SUMS --inputs ~/image-inputs --output image-inputs.tar
ci fetch-image-inputs --url https://packages.example/team/image-inputs/1/image-inputs.tar --sha256 <64 hex> \
  --checksums ci/image/SHA256SUMS --output ~/image-inputs
FORGEJO_TOKEN=<token> ci upload-generic-package --forge https://codeberg.org --owner team --package image-inputs \
  --package-version 1 --file image-inputs.tar --sha256 <64 hex>
```

- `pack-image-inputs` hashes each file that `SHA256SUMS` lists in `--inputs`, refuses a missing file and another hash,
  and writes exactly the listed files as one uncompressed tar archive. The entries are in ordinal path order with a
  fixed mode, owner and time, so the same inputs give the same bytes. A file that the list does not name is left out.
  The one line on standard output ends with the SHA-256 of the archive. Upload the archive where the repository can
  pin it, such as a generic package of a registry or a release, and record the address and that hash beside the recipe.
- `upload-generic-package` uploads `--file` under its own name as a
  [generic package](https://forgejo.org/docs/latest/user/packages/generic/) of the Forgejo instance `--forge`, to
  `<instance>/api/packages/<owner>/generic/<package>/<version>/<file name>`. It first requires the file to have
  `--sha256` and sends the file only then. After the upload it downloads that address without credentials, as
  `fetch-image-inputs` does, and requires the same SHA-256, so a package that only its owner can read fails the
  command; the packages of an owner are public only when the owner is. The one line on standard output holds the
  address and the SHA-256 to pin. The file may be any file, not only an archive of image inputs.
- The token of `upload-generic-package` comes from `FORGEJO_TOKEN` and must be allowed to write the packages of
  `--owner`. No argument takes it, only the upload request carries it, to the given instance over HTTPS and without
  following a redirect, and no message holds it. Without a token the command sends no request.
- The registry never replaces a file: when the version already holds a file of that name, the command fails and the
  stored file stays. Upload a changed file as another version. `--owner`, `--package`, `--package-version` and the
  name of the file hold only letters, digits, `.`, `-`, `+` and `_`, and not dots alone; the registry itself accepts
  more characters in a version. The upload has 30 minutes, and each attempt of the download five.
- `fetch-image-inputs` downloads `--url` over HTTPS, without credentials and with redirects only to HTTPS, and
  requires the archive to have `--sha256`. Every entry must be a regular file that `SHA256SUMS` lists once and must
  match its hash there, and every listed file must be in the archive: a changed, missing or extra file fails the
  command. The files appear in `--output` only after all of them are verified; the directory must not exist yet, and
  the command creates it beside a scratch directory in the same parent, which it removes.
- `--url` is an absolute HTTPS address without user information or a fragment. `--max-mib` bounds the download and
  defaults to 1024.
- Relative paths of the three commands resolve from the current directory.

The commands keep no state and name no host: the consuming repository chooses where the archive lives.

### Update a job image pin

`dotnet ci update-image-pin` moves one image to another tag and digest in every file that the pin check reads. It
replaces text, so comments, layout, line endings and a byte order mark stay, and the tag and the digest of a reference
change together. It sends no request: the digest is the one the registry reported when the image was pushed.

```sh
ci update-image-pin --image registry.example/team/ci --tag 2.0.0 --digest sha256:<64 hex>
ci update-image-pin --image registry.example/team/ci --tag 2.0.0 --digest sha256:<64 hex> --force
```

Without `--force` the command lists each reference that would change as `<path>:<line>: <reference>` and writes
nothing. With `--force` it writes the files. A second run with the same arguments reports that nothing changes.

- `--image` is `<registry>/<name>` without tag and digest. Only a reference that starts with this name changes: an
  image whose name merely ends in it, such as the same path behind a mirror, is another image.
- The command exits 2 and writes no file when no file names the image with a tag and a SHA-256 digest, when the root
  is no Git work tree, or when a file that would change is not the content that `HEAD` holds at its path: a file with
  changes, an untracked or ignored file, a file that `git status` is told to overlook, and a file of a submodule or of
  a nested repository.
- It also exits 2 when any workflow or action file is a link, larger than 1 MiB or not UTF-8, and when YAML writes a
  reference of the image with an escape or over several lines, because text replacement cannot reach that form and the
  pin check would still accept the old reference.
- A reference inside a command line of a `run:` step changes too. A reference that an expression or a variable composes
  is not a literal, so the command does not find it; the pin check refuses it.
- `--workflows` names the further workflow directory that `verify-workflows` is given.
- The files are written one after another. When writing one fails, the earlier ones are already written; each was the
  content of `HEAD` before, so `git restore` returns them.

One call updates one checkout. To move several repositories to a published image, run in each one:

```sh
git switch --create ci/image-2.0.0
ci update-image-pin --image registry.example/team/ci --tag 2.0.0 --digest sha256:<64 hex> --force
ci verify-workflows --no-lint
git commit --all --message "ci: move the job image to 2.0.0"
```

Then open a pull request, so the repository's jobs run in the new image before the change merges.

### Lint workflow changes

After the pins pass, the command lints. Install an Actionlint binary at the version and SHA-256 digest reviewed by the consuming repository. With complete
Git history and both pull request revisions available, pass those revisions as full object IDs:

```sh
dotnet ci verify-workflows --base "$BASE_SHA" --head "$HEAD_SHA" --report TestResults/workflow-lint.json
```

The command checks changed workflow files in the current checkout. Changes to a shared action or Actionlint
configuration, an unavailable comparison or a run without revisions trigger full lint. By default the command
invokes `actionlint` from `PATH`. Use `--actionlint` for another path. A failing run returns a nonzero exit code
and writes the scope and outcome to the requested JSON file.

Forgejo checkouts using Actions-compatible syntax can pass `--workflows .forgejo/workflows` to select that directory.
Actionlint resolves local reusable-workflow references through its GitHub project discovery under `.github/workflows`.

### Use the pinned tools on either forge

Keep the reviewed `candidate.json` in the consumer repository. Use a verified `ci` tool to stage the exact release
assets: on Linux x64 the [prebuilt tool](#stage-with-the-prebuilt-tool), elsewhere a tool built from a checkout of the
SharedKernel revision the pin names, with the same SDK, which is passed as `--library-root`:

```sh
dotnet ci stage-candidate --pin .config/sharedkernel-candidate.json --library-root "$SHAREDKERNEL_CHECKOUT" --output .local/sharedkernel-feed --repository danigutsch/PandaBear.SharedKernel --forge github
```

To stage assets from Forgejo, pass its URL with `--forge` and the corresponding owner and repository with
`--repository`. The staging command verifies the release manifest identity and every pinned SHA-256 digest.
Install `PandaBear.SharedKernel.CI.Tool` and `PandaBear.SharedKernel.RepoConfig.Tool` at the manifest version
from the staged feed, using the package source mapping above. Run the same `ci select`, `ci verify-format`,
`ci verify-workflows`, and [`repo verify-json`](../SharedKernel.RepoConfig.Tool/README.md#usage) commands on
either forge. Use `selection.json` to drive the jobs and the optional lint reports to consume diagnostics.

### Configuration

`select`, `run`, `local-check`, `openapi`, `coverage`, `run-mutation-tests`, `plan-mutation-tests`, and `verify-mutation-score` read `<root>/.config/sharedkernel-ci.json`: strict JSON of at most 1 MiB with camelCase property names that
match exactly. Comments, trailing commas, and unknown, repeated, or missing properties are errors, and every error names
the file and the JSON path of the problem.

```json
{
  "version": 1,
  "solution": "App.slnx",
  "selection": {
    "fullValidation": [".github/*", "*.props", "*.targets", "src/Shared/*"],
    "fullBuild": [".editorconfig", "src/Analyzers/*"],
    "documentation": ["docs/*", "README.md"],
    "alwaysSelected": ["tests/Architecture.Tests/Architecture.Tests.csproj"],
    "requireCoveringTests": true,
    "testPaths": [
      { "paths": ["config/*"], "tests": ["tests/Config.Tests/Config.Tests.csproj"] }
    ]
  },
  "slices": [
    { "name": "fast", "projects": [], "shardSeconds": 600 },
    {
      "name": "system",
      "projects": ["tests/System.Tests/System.Tests.csproj"],
      "openApi": ["admin"],
      "playwright": { "project": "tests/System.Tests/System.Tests.csproj", "browsers": ["chromium"] }
    },
    {
      "name": "database",
      "projects": ["tests/Database.Tests/Database.Tests.csproj", "tests/Outbox.Tests/Outbox.Tests.csproj"],
      "service": {
        "project": "tests/Database.Host/Database.Host.csproj",
        "readyFileVariable": "APP_SERVICES_READY_FILE",
        "valueVariables": ["APP_DATABASE_CONNECTION_STRING", "APP_CACHE_CONNECTION_STRING"],
        "readyTimeoutSeconds": 300,
        "stopTimeoutSeconds": 60
      }
    }
  ],
  "defaultSlice": "fast",
  "openApi": [
    {
      "name": "admin",
      "project": "src/Admin.Api/Admin.Api.csproj",
      "generateProperty": "GenerateAdminOpenApiArtifacts",
      "refreshProperty": "RefreshAdminOpenApiArtifacts",
      "preserveEnvironment": ["REMOTE_CONTAINERS"]
    }
  ],
  "coverage": {
    "thresholdPercent": 80,
    "include": ["src/*.cs", "src/*.razor"],
    "exclude": ["*/Migrations/*", "*/obj/*", "*.g.cs", "*.generated.cs"],
    "symbolDirectories": ["src"],
    "ownership": {
      "owners": [{ "tests": "Application.Tests", "covers": ["src/Domain/*"] }],
      "nonOwners": ["*.Testing"]
    }
  },
  "mutation": {
    "strykerVersion": "4.15.0",
    "configFiles": ["tests/Domain.Tests/stryker-config.json", "tests/Application.Tests/stryker-config.json"],
    "shardSourceLines": 4000,
    "minimumScores": { "tests/Domain.Tests/stryker-config.json": 85 },
    "exemptions": ".config/mutation-exemptions.json"
  }
}
```

| Property | Meaning |
| --- | --- |
| `version` | `1`. |
| `solution` | The `.slnx` whose projects are selected, relative to the root. |
| `qualityBuild.governedPackageIdPrefix` | Optional quality build configuration. Include packable projects with this explicit package ID prefix and projects with `GovernedLiteralProject=true`. |
| `qualityBuild.projects` | Solution project paths required for repository quality checks on every partial build. |
| `selection.fullValidation` | Path patterns whose change selects every test project. |
| `selection.fullBuild` | Optional. Path patterns whose change builds every project and selects tests as any other path does. |
| `selection.documentation` | Path patterns whose change selects nothing while every tracked build file is inert. |
| `selection.alwaysSelected` | Test projects that run whenever a change selects any project. |
| `selection.testPaths[].paths` | Optional section. Path patterns, at least one, of files that no solution project owns and that only some test projects read. |
| `selection.testPaths[].tests` | The solution test projects, at least one, that a change of a matching path selects, plus `alwaysSelected`. |
| `selection.requireCoveringTests` | Whether a changed project that no selected test project depends on selects every test project. |
| `slices[].name` | Lowercase letters and digits in words separated by `-`, other than `build`. It names the matrix entry, the filter, and the `<name>_required` output. |
| `slices[].projects` | The slice's test projects. Each is a test project of the solution, listed in at most one slice without a `runner`. Only the default slice may list none. |
| `slices[].runner` | Optional runner label of letters, digits, `.`, `_`, and `-`, such as `windows-latest`. The jobs of the slice run on that runner, and the slice repeats its test projects there: each also stays in the slice that runs it on the runner of the other jobs. The default slice names none, such a slice has no `service`, and no other slice is named after it with `-<digits>` or `-evidence` added, because its jobs and evidence carry such names. Use it for code that only another operating system reaches; `coverage verify` merges the reports of all jobs. The workflow that starts the jobs decides which labels it accepts, as `slice-runners` of `ci-reusable.yml` does. |
| `slices[].shardSeconds` | Optional, at least 1. The seconds of measured test time that one job of the slice runs. `select` splits the selected test projects of the slice into shards of about that size, each project in one shard, and lists one `matrix` entry for each. The seconds of a test project come from `.config/test-durations.json`, which [`record-test-durations`](#record-test-durations) writes; a project without an entry counts one second. The projects of a shard run in parallel, so a shard is never faster than its longest project. Without it the slice is one job. |
| `slices[].openApi` | Optional names of `openApi` targets that the slice generates after its build and before its tests run. |
| `slices[].playwright.project` | Optional; a test project that the slice lists, whose build output holds `playwright.ps1`. `run --install-playwright` installs the browsers whenever the slice has a selected test project, and builds this project for it when it is not selected. |
| `slices[].playwright.browsers` | The browsers to install, such as `chromium`: lowercase letters, digits, and `-`, starting with a letter. At least one. |
| `slices[].playwright.onlyShell` | Optional, default `false`: install only the headless shell of Chromium, not the full browser. Set it when the slice's tests never run headed. |
| `slices[].service.project` | Optional section. A project of the solution that is not a test project and that no slice lists. `run` starts it with `dotnet run` before the slice's tests and stops it after them; see [Services](#services). |
| `slices[].service.readyFileVariable` | The environment variable, in the service's environment, that names the file where the service writes its values: letters, digits, and `_`, not starting with a digit, and not `GH_TOKEN`, `GITHUB_TOKEN`, or `FORGEJO_TOKEN`. |
| `slices[].service.valueVariables` | The environment variables, at least one, that carry the values the service writes into the slice's test run, and only there; one service can serve several things, such as a database and an analytics server. Each follows the rules of `readyFileVariable` and differs, ignoring case, from it, from the other names of the list, and from the `valueVariables` of every other slice. |
| `slices[].service.projectVariables` | Optional mapping from every project of this slice to the `valueVariables` its fixtures borrow. The host receives the selected names as individual arguments after `--`, in declaration order, and writes one ready-file line per selected name. An unlisted project assigned to the default slice receives the full handover for that run. Omit the mapping for hosts that always supply every output. |
| `slices[].service.readyTimeoutSeconds` | Optional, from 1 to 3600, default 300: how long the service has to write its values, enough for image pulls on a cold runner. |
| `slices[].service.stopTimeoutSeconds` | Optional, from 1 to 3600, default 60: how long the service has to exit after its standard input closes before its process tree is killed. A service that removes containers needs more than the two minutes that the container runtime may take, because it removes them while it exits and a kill interrupts that; a helper that the service detached, such as Aspire's DCP process, can still remove what a killed service left, but that is a safety net and not the plan. |
| `defaultSlice` | Optional; the slice that runs the selected test projects that no slice lists. Without it, every test project of the solution must be in a slice. |
| `openApi[].name` | Optional section. A target name: lowercase letters and digits in words separated by `-`, unique. |
| `openApi[].project` | The project that `dotnet build` builds for the target. |
| `openApi[].generateProperty` | The MSBuild property set to `true` to generate the documents: letters, digits, and `_`, not starting with a digit. |
| `openApi[].refreshProperty` | The MSBuild property set to `true` to generate the documents and refresh their committed copies. |
| `openApi[].preserveEnvironment` | Optional names of parent environment variables, letters, digits, and `_`, not starting with a digit and none repeated, that the target's build keeps when they have a value, in addition to the fixed minimal environment. The list is for non-secret flags: a name containing `TOKEN`, `SECRET`, `PASS`, `AUTH`, `KEY`, `CREDENTIAL`, `PRIVATE`, `CERT`, `CONNECTION`, `SAS`, or `SIGNATURE`, in any case, is an error, as is a name that starts with `LD_` or `DYLD_` or is `DOTNET_STARTUP_HOOKS`, and `ASPNETCORE_ENVIRONMENT`, `DOTNET_ENVIRONMENT`, or `OpenApiGenerationEnvironment` in any case, because the project's `OpenApiGenerationEnvironment` MSBuild property selects the host environment. The names cannot replace `PATH` or the telemetry and first-run settings. |
| `coverage.thresholdPercent` | Optional section, required by `coverage`. The least share, from 0 to 100, of the changed executable lines and conditions that the tests cover. |
| `coverage.include` | Path patterns of the source files whose added lines count. At least one. |
| `coverage.exclude` | Path patterns of included files whose added lines do not count, such as generated code. |
| `coverage.symbolDirectories` | Directories whose `bin/Release` directories hold the portable PDBs that `coverage record-symbols` records. At least one. |
| `coverage.ownership` | Optional. When present, even as `{}`, `coverage verify` counts a changed line as covered only when a test project that owns its source project hit it; see [coverage](#coverage). Without it, every report counts. |
| `coverage.ownership.owners` | Optional entries `{ "tests": <test project name pattern>, "covers": [<source path patterns>] }` that add ownership to the name rule. |
| `coverage.ownership.nonOwners` | Optional patterns for the names of test projects that own nothing, even by name or by an `owners` entry. |
| `mutation.strykerVersion` | Optional section, required by `run-mutation-tests`. The exact `dotnet-stryker` package version, such as `4.15.0`: three numbers and an optional prerelease label. |
| `mutation.configFiles` | The Stryker config files that `run-mutation-tests` runs, in order. At least one, none repeated. |
| `mutation.shardSourceLines` | Optional. The number of source lines that one job mutates, at least 1. A config whose project has more is split into shards of about that size; see `plan-mutation-tests`. |
| `mutation.minimumScores` | Optional. The lowest score, from 0 to 100, that `verify-mutation-score` accepts for each named entry of `mutation.configFiles`. |
| `mutation.exemptions` | Optional. The repository-relative JSON file that lists the mutants that need no killing; see `verify-mutation-score`. |

Paths are relative to the root, use `/`, and have no empty, `.`, or `..` segment; they resolve under the root without
following symbolic links. Patterns match the whole repository-relative path with
`FileSystemName.MatchesSimpleExpression(pattern, path, ignoreCase: false)`: `*` matches any characters, including `/`,
and `?` matches one.

A test project references `xunit.v3.mtp-v2` or sets `IsTestProject` to `true`. `select` and `local-check` ask MSBuild about
every project whose own file does not say so, so a `Directory.Build.props` file, an import and a condition count as they do
in a build. A project with several target frameworks is a test project when it is one for any of them. A project that
inherits the package and holds no tests removes it with `<PackageReference Remove="xunit.v3.mtp-v2" />`.

The question is one `dotnet msbuild` process in the root, so it needs the SDK that `global.json` selects. It restores and
compiles nothing, but it evaluates the projects and runs their `InitialTargets`, as every build does, so run it only on a
revision whose code may run on the machine. MSBuild downloads a project SDK that comes from a NuGet package and is not in
the package cache. The command fails when MSBuild cannot evaluate a project or a project does not import the common targets
of MSBuild. The question differs from a build in three ways:

- It leaves out what a restore generated, so a package that sets `IsTestProject`, such as `Microsoft.NET.Test.Sdk`, does
  not count. Set the property in the repository.
- It uses the default configuration, so a condition on `Release` does not hold.
- It replaces `CustomAfterMicrosoftCommonTargets`, so a file that the repository names there does not count.

### select

Compares `--base` with `HEAD` and writes the validation plan to `--selection` (default `TestResults/selection`). The
changed paths are `git diff --name-only --no-renames -z <base>...HEAD`, after `git merge-base --is-ancestor <base> HEAD`
confirms that the base is an ancestor of `HEAD`; each Git command stops after 30 seconds. Without `--base`, or with an
empty one, one that is not a 40- or 64-character hexadecimal object ID, one that is not an ancestor of `HEAD`, or a
failed or stopped comparison, every test project is selected with the reason. Git never receives a `--base` that is not
an object ID.

Each changed path is classified in order:

1. A `Directory.Packages.props` whose `git show <base>:<path>` differs from the checkout only in `PackageVersion` and
   `GlobalPackageReference` items and comments builds every project and selects no test project itself: a locked
   restore fails unless every lock file that the version reaches changes with it, and those `packages.lock.json` files
   select their projects through rule 6. The rule applies only while every test project of the solution has a
   `packages.lock.json` beside it; otherwise, and for any other change of the file, the path is classified by the rules below.
2. A path that matches a `fullValidation` pattern selects every test project.
3. A path that matches a `fullBuild` pattern builds every project: the plan lists every solution project in
   `buildProjects`, and the rules below select its tests. A matching path that no project owns and no `testPaths` rule
   names selects no test project. Use it for inputs that change what compiles and not what tests do, such as analyzer
   sources and `.editorconfig`.
4. A path that matches a `documentation` pattern selects nothing while every tracked build file is inert and no project
   includes the path through an explicit item path; an included path is classified as any other path, and when a
   project has an item that selection cannot resolve, the path selects every test project. A build file
   is a `*.csproj`, `*.props`, or `*.targets` file that `git ls-files` lists. An inert file has no `Exec`, `UsingTask`,
   or `ReadLinesFromFile` element and no `System.IO.File` property function, and imports only `Sdk.props` and
   `Sdk.targets` of `Microsoft.NET.Sdk`, or, in a `Directory.Build.props` or `Directory.Build.targets`, the file of the
   same name above it through `$([MSBuild]::GetPathOfFileAbove('<name>', '$(MSBuildThisFileDirectory)..'))` (or `../`).
   Otherwise the path is classified as any other path.
5. A path that matches a `testPaths` pattern selects the test projects of the first matching rule, even when a solution
   project directory contains it, and no other project.
6. Any other path is owned by the projects that compile it through an explicit `Compile` path or include it through an
   explicit `None`, `Content`, `EmbeddedResource`, or `AdditionalFiles` path (a linked fixture or data file), and by the
   solution project whose directory most closely contains it. A path without an owner selects every test project.

Selection asks MSBuild only which projects are test projects. It reads `ProjectReference`, `Compile`, and those data items
from project files without evaluating MSBuild. A project file that cannot be read, imports anything other than `Sdk.props` or `Sdk.targets` of `Microsoft.NET.Sdk`, or has
a reference or compile item with a property, an item, a metadata reference, a wildcard, or a list, or that resolves
outside the solution, makes the references uncertain, and a change that needs them selects every test project. A data
item with a wildcard or a list is uncertain only when it reaches outside its project directory, whose own files that
project already owns; a data item with a property, an item, or a metadata reference, such as a packed build output, is
not followed.

The selected test projects are the test projects among the owning projects and the projects that reference them
directly or transitively, plus `alwaysSelected`. With `requireCoveringTests`, a changed project that no selected test
project depends on or is selects every test project. A slice runs only its selected test projects; the default slice
also runs the selected test projects that no slice lists. A change of no path selects nothing.

The plan directory receives:

- `selection.json`: the revision, the base, `fullValidation`, `buildRequired`, `documentationOnly`, the reasons, the
  selected non-test projects (every solution project for full validation), and every slice with whether it is required
  and its selected test projects, each with the changed paths that selected it (`alwaysSelected` for a configured one;
  none for full validation).
- `<slice>.slnf` for each slice with a selected test project: a solution filter that lists exactly those test projects.
  For full validation, it lists every test project of the slice.
- `build.slnf` when a non-test project is selected: a solution filter of the selected non-test projects; for full
  validation, of every solution project.
- `quality.build.slnf` for a partial build when `qualityBuild` is configured. It includes the affected build and selected
  test projects, the governed literal projects, and the configured projects for repository quality checks.

SharedKernel pull requests with a partial selection build the quality filter after restoring the whole solution in
locked mode. The full restore supplies assets for lock coverage checks, and the filtered build supplies compiler inputs
for the governed literal check. Full validation continues to build the whole solution.

A filter names the solution relative to the filter and lists projects relative to the solution, in ordinal order, with
`/` separators. `dotnet restore`, `dotnet build`, and `dotnet test --solution` accept a filter in place of the solution
and load only the listed projects and the projects they reference. Filters that an earlier plan left in the directory
are deleted. Selection reasons go to standard output.

`--github-output <path>` appends these lines to a GitHub Actions output file:

| Output | Value |
| --- | --- |
| `build_required` | `true` when any project is selected. |
| `documentation_only` | `true` when the change selects nothing because it touches only documentation, or nothing. |
| `matrix` | A JSON array with one object for each test job, in configuration order: `id` names the job and its evidence, `slice` is the slice, `shard` is `<index>/<count>` or empty, and `runner`, only for a slice with `slices[].runner`, is that label. A slice with a selected test project is one entry, such as `[{"id":"fast","slice":"fast","shard":""}]`; a slice that `slices[].shardSeconds` splits is one entry for each shard, with the ids `fast-1`, `fast-2` and so on. |
| `<slice>_required` | `true` when the slice has a selected test project; one line per configured slice. |

### run

```text
dotnet tool run ci -- run --slice <name> --coverage --install-playwright --playwright-dependencies --github-summary "$GITHUB_STEP_SUMMARY"
dotnet tool run ci -- run --slice <name> --shard <index>/<count>
```

Runs the selected test projects of the plan in `--selection` (default `TestResults/selection`). Each `--slice` names a
slice; several slices run together, and without `--slice` every required slice runs. `--shard` takes the `shard` of a
`matrix` entry and runs that shard of the one slice named, with its evidence in `execution-<id>`; an empty value runs
the whole slice, and a count other than the one the selection gives fails. The run rejects a plan recorded for
another revision, an unknown slice, and a plan that names a test project outside the checkout or through a symbolic
link. When the slices have no selected test project, standard output says so and nothing is built.

The run writes a solution filter, `tests.slnf`, of the selected test projects and the projects of the slices'
`openApi` targets and services to its execution directory, `execution-<slice>` (several slices join their names with `+`, as in
`execution-fast+system`; without `--slice`, `execution`) in the plan directory. With `--install-playwright`, when a running
slice's `playwright.project` is not a selected test project, the run also writes `build.slnf`, the projects of `tests.slnf`
and those `playwright.project`s: restore and build use it, so the installer is built, and the test run still uses
`tests.slnf`, so only the selected test projects run. The run deletes a `build.slnf` that an earlier run left, and then:

1. `dotnet restore tests.slnf --locked-mode` (or `build.slnf`);
2. `dotnet build tests.slnf -c <configuration> --no-restore` (or `build.slnf`);
3. for each `openApi` target of the slices, in order, the target's build with its generate property, as `openapi
   generate` runs it, with `-c <configuration>`;
4. with `--install-playwright`, `install-playwright` for the `playwright.project` of each slice with a selected test project, with its
   browsers, `--configuration <configuration>`, `--only-shell` when `playwright.onlyShell` is set, and, with `--playwright-dependencies`, `--with-dependencies`;
5. for each slice with a `service`, in configuration order, the service, as [Services](#services) describes;
6. one `dotnet test --solution tests.slnf -c <configuration> --no-build --no-restore --results-directory results`, with
   native MTP module scheduling and no module-parallelism cap, and after it the stop of the services in reverse order.

`--configuration` defaults to `Release`. `--coverage` adds `--results-directory-layout per-module -- --coverlet
--coverlet-output-format cobertura`, so each test project writes its Cobertura report under
`results/<project>/<target-framework>_<runtime>`, and the run fails when a selected test project produced no
`*.cobertura*.xml` report. The run then rewrites each report so that it names every file of the repository by its path in
it with `/` separators, so `coverage verify` can read it on a host with another root or operating system. The test projects need the `coverlet.MTP` extension. Results that an earlier run left are
deleted before the tests run.

Each `--exclude-trait <name=value>` leaves out the tests with that xUnit trait: the run passes `--filter-not-trait
<name=value>` to the test run, after `--` and after the coverage arguments. Repeat the option for several traits. The
name and value are non-empty and contain no whitespace, and the name does not start with `-`. A consuming repository
uses this to run, in an environment that lacks an external dependency, every test except the ones that need it.

Each phase writes its standard output to `<phase>.log`, or its failure message when it fails, and to standard error.
Whether the run succeeds, fails, or is canceled, configuration and plan loading included, the execution directory
receives `phase-timings.tsv` (phase, start, duration in seconds, and status, then a `total` line), `manifest.json` (the
revision, the status, the slices, the configuration, the options, the test projects, and the phases with their logs),
and `diagnostics.txt` (the same facts, the escaped failure message, and every file in the directory). `--github-summary
<path>` appends a table of the phases to a GitHub Actions step summary. A failed phase's standard output and standard
error appear in its failure message on standard error.

#### Services

A slice's `service` is a process that all of the slice's test projects share, such as one host that runs a database
server and an analytics server, and that only `run` can start once for them. The configuration names its project, the
variable that tells it where to write its values, and the variables that hand the values to the tests. The protocol is:

1. The service project is in `tests.slnf`, so restore and build cover it. After the build, the OpenAPI generation, and
   the Playwright install, `run` starts it from the root with `dotnet run --project <project> -c <configuration>
   --no-build --no-restore --no-launch-profile`. `dotnet run` passes its redirected standard input to the application,
   so closing the input reaches the service as end-of-file, and the application's exit code is the exit code of
   `dotnet run`.
2. The service's environment is the tool's, without `GH_TOKEN`, `GITHUB_TOKEN`, and `FORGEJO_TOKEN`, without any of the
   `valueVariables`, and with `readyFileVariable` set to the absolute path of a file in a fresh temporary directory.
   Only the current user can enter that directory (mode 0700 on Unix), and it lies outside the execution directory, which CI uploads as an
   artifact. Standard input is a pipe that the tool holds open. Standard output and standard error stream to
   `service-<slice>.stdout.log` and `service-<slice>.stderr.log` in the execution directory, where the `service-<slice>`
   phase log names them.
3. When what it serves is ready, the service writes its values to the ready file in UTF-8, one `NAME=value` line for each
   of the requested `valueVariables` in any order, where `NAME` is the variable exactly: it writes `<file>.tmp` and moves it over
   the file, so the file never exists before every line is whole. The run polls for the file. A file of only white space
   is not ready yet. Otherwise, after an optional byte order mark, every line must name one of the variables, each
   variable once, with a value that, trimmed, is not empty and free of control characters; the file is at most 4 KiB. A
   file that breaks a rule fails the run with a message that names the line and the variable, never a value, and never
   what a line that names no variable holds. As soon as the run has read the values it deletes the file, so a run that is
   cut short leaves an empty directory and no credential. If the service exits first, the run fails with the exit code
   and the log paths. If `readyTimeoutSeconds` pass first, the run fails too.
4. The test phase runs with each value in its variable, in the environment of that child process only. The values are
   never arguments, and no earlier phase and no other process receives them. The run replaces each value in the test
   output and in the failure message of the test phase with `[redacted]`; it cannot know forms that the tests derive from
   a value, so tests must not print connection strings.
5. After the test phase, and after a failure or a cancellation of any phase, the run closes the service's input. The
   service reads end-of-file as the request to release what it started and exit with code 0. The run waits up to
   `stopTimeoutSeconds` and only then kills the service's process tree, because the service releases what it started
   while it exits and a kill interrupts that. A helper that the service detached, such as Aspire's DCP process, outlives
   the kill and removes what a killed service left within seconds, but that is a safety net and not the plan. The run
   then finishes the logs and deletes the temporary directory.

A service that was killed, exited with a non-zero code, or left its directory fails a run that would otherwise pass. It
never replaces an earlier failure: the first failure is the one that the run reports, and `diagnostics.txt` lists both.
If the tool dies, the service still sees end-of-file, because the pipe closes with the tool. Each service adds a
`service-<slice>` phase, which starts it and waits for its values, and a `service-stop-<slice>` phase to the evidence.
A slice without a `service` runs as before.

### local-check

```text
dotnet tool run ci -- local-check --base origin/main
dotnet tool run ci -- local-check --base origin/main --strict -- --filter-not-trait Category=Slow
```

A check for a sandbox that refuses to create Unix domain sockets, where `dotnet test` and project-mode `dotnet format`
crash with `SocketException (13)`. It needs no socket itself, and it is the lane for an agent in such a sandbox; it does
not replace `run` or CI. It reads the same `.config/sharedkernel-ci.json` and adds nothing to it.

`--base` is any revision of the checkout, such as `origin/main` (without it, every test project is selected). The tool
resolves it to a commit and selects as `select` does, with the committed changes since it and also the uncommitted
changes of the working tree and its untracked, not ignored files. Selection reasons go to standard output first, and
the plan, the solution filter `local-check.slnf`, and a log per lane go to `--selection` (default
`TestResults/local-check`). A test project of a slice that has a `service`, `openApi` targets, or `playwright` browsers is
not run, because only `run` provides what it needs; the report lists it.

The lanes run in order, each reported as `passed`, `FAILED`, or `SKIPPED` with its duration:

1. `whitespace`: `dotnet format whitespace --folder <directory> --verify-no-changes --exclude bin/ obj/` for the
   directory of each selected project (a directory inside another selected one is covered by it). A failure names each file
   and the command that fixes it.
2. `build`: `dotnet restore <filter> --locked-mode -m:1`, then `dotnet build <filter> -c <configuration>
   --no-restore -m:1`. Every child process runs with `MSBUILDDISABLENODEREUSE=1`,
   `DOTNET_CLI_USE_MSBUILD_SERVER=false`, and `DOTNET_CLI_TELEMETRY_OPTOUT=1`. Code-style enforcement in the build fails it,
   but not every IDE rule: see below.
3. `tests`: for each selected test project, `dotnet msbuild <project> -getProperty:TargetPath` finds the built assembly, and
   the test executable next to it (or `dotnet <assembly>` without one) runs with `--progress off` and the arguments after
   `--`, such as a trait filter, run. The arguments go to every selected test project, so a filter that names one project's
   tests makes the others run no test and fail with exit code 8. A test run that ran no test fails. A project whose
   `TargetPath` is empty, such as a multi-target project, is not supported and is listed as not run.

`--configuration` defaults to `Debug`. `--timeout-minutes` (default 30, 1 to 1440) bounds each child process: past it the
process tree is killed and the lane fails with `timed out`. A child process that prints `SocketException (13)` or `(1)`, or
`Permission denied` on a line with the word socket or pipe, is reported as `The sandbox blocks Unix domain sockets` with a pointer to `dotnet sandbox doctor`,
and is a failure, not a skip. A child process that cannot start, such as a missing `dotnet`, skips its lane with the
reason. Child process output in the report is the last 20 lines, shortened and escaped.

The report always ends with what the lane does **not** check, so a green result is never read as complete: project-mode
`dotnet format` style and analyzer rules (CI also reports IDE0002 and others that only that mode finds), coverage
collection, `dotnet test` itself, and the whitespace of source files that a project compiles from outside its own
directory, such as the diagnostic IDs a code-fix project links from its analyzer project, because folder mode visits only project directories. It also lists each selected test project that was not run, and why.

The exit code is 0 only when at least one lane passed and every lane that ran passed. `--strict` also fails when a lane or a selected test project
could not run, for CI. The command fails, and checks nothing, outside a Git work tree, for a `--base` that is not a
commit, and when the change selects no project, so it cannot pass having checked nothing.

### openapi

```text
dotnet ci openapi generate [--target <name>]... [--root <path>]
dotnet ci openapi refresh [--target <name>]... [--root <path>]
```

Builds the `openApi` targets of the configuration, each named `--target` in order, or every target in configuration
order: `dotnet build --no-restore <project> -p:<generateProperty>=true`, or `<refreshProperty>` for `refresh`. Each
build runs through the dotnet host that runs the tool, from the root, with an environment that keeps only `HOME` and
`TMPDIR` (on Windows `TEMP`, `TMP`, `USERPROFILE`, `APPDATA`, `LOCALAPPDATA`, `SystemRoot`, and `ComSpec`),
`NUGET_PACKAGES` when it is the repository's `.nuget/packages`, and a `PATH` of the dotnet host directory and the system
directories, plus the variables that the target's `preserveEnvironment` lists. It turns off telemetry and the first-run
experience and disables OpenTelemetry export. Credentials, connection strings, proxies, and startup hooks of the parent
environment do not reach the build. The tool sets no host environment variable: the .NET 11 `OpenApiGenerationEnvironment`
MSBuild property selects the environment that build-time document generation starts the app in, and
`PandaBear.SharedKernel.OpenApi` sets it to `OpenApiGeneration`, the environment that
`SharedKernel.OpenApi.OpenApiGenerationMode` recognizes, unless the project sets it. Reference that package, directly or
transitively, from the target project, or set the property there. Restore the projects first. A configuration without
`openApi` targets fails the command.

### install-playwright

```text
dotnet ci install-playwright --project <path> [--browser <name>]... [--with-dependencies] [--only-shell] [--configuration <name>] [--root <path>]
```

Evaluates the project's `OutputPath` with `dotnet msbuild <project> -getProperty:OutputPath`, with
`-p:Configuration=<name>` when `--configuration` is given, normalizes its `\` and `/` separators, resolves it from the
project directory, and runs `pwsh <output>/playwright.ps1 install`, with `--with-deps` for `--with-dependencies`, `--only-shell` for `--only-shell`, and
the browsers. Without `--browser`, Playwright installs its default browsers. The tool writes each line of the installer to standard error with its UTC time as it arrives, then reports the
duration of the evaluation and the installer. Build the project first; the command fails
when the output has no `playwright.ps1`.

### coverage

```text
dotnet tool run ci -- coverage measure-staged --report TestResults/selection
dotnet tool run ci -- coverage record-symbols
dotnet tool run ci -- coverage verify --report artifacts --base "$BASE_SHA" --symbols TestResults/symbol-evidence.json
```

`coverage measure-staged` measures the added lines in `git diff --cached HEAD` after you stage the changes and
collect fresh Cobertura reports. It uses the repository's `coverage.include` and `coverage.exclude` patterns. Each
`--report` names a Cobertura file or a directory searched recursively for `*.cobertura*.xml`. Repeat the option to combine
reports. The command prints per-file executable line and condition counts and the combined count. A file absent from
the reports counts as zero executable lines and conditions when a local Release PDB matches its source hash and maps no
executable code to it. Rebuild with `-c Release` to refresh those symbols. The command rejects other missing files and
tracked files that differ from the Git index. Use `coverage verify` to enforce the committed gate.

For a staged stack, pass `--base <object-id>` with the full Git commit or tree ID of the parent you want to
compare directly against the staged changes. Before applying the upper layer, `git write-tree` prints the ID
of a staged parent. The option works with both `--report` and `--evidence` and defaults to `HEAD`.

For a verified local staged measurement, stage the intended source, then use the same tree to collect and measure:

```sh
dotnet tool run ci -- run --slice library --coverage --coverage-evidence
dotnet tool run ci -- coverage measure-staged --evidence TestResults/selection/execution-library/results/coverage-evidence.json
```

The capture performs a non-incremental slice build, checks that tracked files match the index and the index tree
stays the same from before the build to after the tests, and writes report hashes beside the fresh results. Keep
the evidence file with its reports. Repeat `--evidence` for captures from separate directories of the same tree.
Measurement diffs the verified tree object and rejects another tree or altered report bytes before producing
counts. For other report producers, use `--report` with reports rebuilt from the same source. The verified local
mode and `--report` are separate options.

`coverage record-symbols` runs after a Release build. It writes `HEAD` and the SHA-256 hash of every `*.pdb` in a
`bin/Release` directory under the `coverage.symbolDirectories` to `--output` (default
`TestResults/symbol-evidence.json`), and fails when there is none.

`coverage verify` checks, in order:

1. that no tracked file differs from `HEAD` (`git status --porcelain --untracked-files=no --ignore-submodules=none`
   prints nothing): the diff covers committed changes, but source files and symbols are read from the working tree, so an
   uncommitted change or deletion fails with a message to commit or stash it, rebuild, and record the symbols again;
   untracked files, such as the reports and the evidence, are allowed;
2. the symbol evidence of `--symbols`: it records `HEAD`, and each file it names is a `bin/Release` `.pdb` under a
   symbol directory, reached without a symbolic link, whose content has the recorded hash;
3. the lines added since `--base`, a full hexadecimal Git object ID, from `git -c core.quotePath=false diff
   --no-ext-diff --no-textconv --no-color --src-prefix=a/ --dst-prefix=b/ --unified=0 --inter-hunk-context=0 --text
   --find-renames <base>...HEAD --`, so repository Git configuration and attributes cannot hide, convert, or move
   changed lines; a path that Git quotes fails the check;
4. the Cobertura reports of each `--report`: a report file, or a directory searched recursively for
   `*.cobertura*.xml`, such as the `results` directory of `run --coverage`. A report with a document type declaration
   is refused. A line is covered when any report hits it, or, with `coverage.ownership`, when a report of an owning test
   project hits it.

With `coverage.ownership`, each report is attributed to the test project named by the directory two levels above it
(the `<test project>/<target framework>/<report>` layout of `run --coverage`); a report elsewhere fails the check. A test
project owns the source project (nearest `.csproj` above the file) that its name gives: `X.Tests` and `X.Tests.<Type>`,
such as `X.Tests.Unit`, own `X`, so `X.Analyzers.Tests.Unit` owns `X.Analyzers`. `owners` adds files, and `nonOwners` removes a test project. Hits from other test projects never
count; the changed lines that only they hit are listed as `incidentalOnly` in the evidence. A changed file that no owning
test project reports fails the check unless the symbols show it without executable code. `coverage measure-staged` does
not apply ownership: it counts every report.

Only added lines of files that match `coverage.include` and no `coverage.exclude` count: each line that a report lists
counts once, plus its conditions. A changed file that no report lists passes only when a recorded portable PDB names it
with the SHA-256 hash of its content and maps no executable code to it, as for a file of interfaces; otherwise the
check fails. The check passes when nothing counts or the covered share reaches `coverage.thresholdPercent`, and
standard output gives the counts.

Whether the check passes, fails, or is canceled, `--output` (default `TestResults/coverage-gate.json`) receives
`passed`, `thresholdPercent`, `covered`, `total`, `revision`, `parents` (both parents of a pull request merge
checkout), `base`, `configurationSha256` (the hash of `.config/sharedkernel-ci.json`), the `reports` read,
`incidentalOnly` (only with `coverage.ownership`: the changed lines that only a non-owning test project hit, by `path`
and `lines`), and the `error` of a failed check. For a pull request merge checkout, pass the merge commit's first parent as `--base`.

To see which changed code is uncovered, add `--details`, `--details-output <file>`, or both:

```text
dotnet tool run ci -- coverage verify --report artifacts --base "$BASE_SHA" --symbols TestResults/symbol-evidence.json --details --details-output TestResults/coverage-details.json
```

`--details` prints, before the totals, one line per counted file, the most uncovered first and then by path: its
uncovered and total lines and conditions, its uncovered lines, and its lines whose conditions are only partly covered.
The counts come from the same measurement as the totals, so they add up to `covered` and `total`: a merged line is
covered when any report hits it, its conditions are those of the report that covers the most, and excluded files and
files without executable code are left out.

`--details-output` writes the same detail as JSON whether the check passes or fails: `counted` (false when the check
failed before it counted, with no files), `covered` and `total` (the sums of the files), and `files`, in the same order,
each with `path`, `covered`, `total`, `uncovered`, `hitLines`, `lines`, `hitConditions`, `conditions`, `uncoveredLines`,
and `partialConditions` (`line`, `covered`, `total`), plus the `error` of a failed check.

#### Whole-repository coverage

From the clean Release build, collect every test module’s report into a fresh directory. Run the verifier with `--whole-repository` to select all committed sources matching the repository’s coverage policy.

```sh
dotnet test --solution SharedKernel.slnx -c Release --no-build --no-restore --results-directory TestResults/whole --results-directory-layout per-module -- --coverlet --coverlet-output-format cobertura
dotnet tool run ci -- coverage record-symbols
dotnet tool run ci -- coverage verify --whole-repository --report TestResults/whole --symbols TestResults/symbol-evidence.json --output TestResults/whole-gate.json --details-output TestResults/whole-details.json
```

The repository check uses the same ownership mapping, Release symbol hashes and threshold as the pull-request check. A tracked source missing from its owners’ reports needs matching symbols proving that it contains no executable code. All reports can establish that a line or condition exists in a compiled target. If another project reports executable lines, the source needs an owner report with executable lines, including when a different target compiled it as an interface only. Only a source’s owners supply its hits when ownership is configured. The verifier checks evidence for each selected source. The operator collecting a whole-suite receipt should also compare its report projects with the selected solution test modules. The receipt records `scope: wholeRepository`, `base: null`, covered and total lines, and covered and total conditions. `--base` selects the existing pull-request comparison. Routine CI uses its existing selected projects.

### stage-candidate

```text
dotnet tool run ci -- stage-candidate --pin .config/sharedkernel-candidate.json --library-root <sharedkernel-checkout> --output .local/sharedkernel-feed --repository danigutsch/PandaBear.SharedKernel --forge github
dotnet tool run ci -- stage-candidate --pin .config/sharedkernel-candidate.json --library-root <sharedkernel-checkout> --output .local/sharedkernel-feed --feed <packages>
dotnet tool run ci -- stage-candidate --pin .config/sharedkernel-candidate.json --output .local/sharedkernel-feed --repository danigutsch/PandaBear.SharedKernel --forge github
dotnet tool run ci -- stage-candidate --pin .config/sharedkernel-candidate.json --output .local/sharedkernel-feed --feed <packages>
```

Stages the packages of a pinned candidate in a local feed. `--pin` names the candidate manifest that the consumer
pins and `--output` the local feed. `--library-root` names the SharedKernel checkout that the running tool was built
from; a prebuilt tool, which is not built by the consumer, is run without it. Exactly one source is used:
`--repository`, the `owner/name` whose `v<packageVersion>` release holds the packages, or `--feed`, a directory
that holds them. `--root` names the consumer repository. `--forge` names the forge that hosts `--repository`: `github`, or
the address of a Forgejo instance, such as `https://codeberg.org`. No forge is the default: `--repository` requires
`--forge`. With `--forge` alone, the repository is the `libraryRepository` of the pin. A candidate built before that
member existed does not have it, and then `--repository` is needed.
`--repository` takes two parts of ASCII letters, digits, `-`, `.`, and `_`, neither of which is `.` or `..`; anything else is a
command-line error. The GitHub client then also applies GitHub's narrower rule, which allows no `.` or `_` in an owner.

Before it sends a request or changes a file, the command checks the pin: strict JSON of at most 1 MiB, without
comments, trailing commas, or a repeated property; `libraryRevision` of 40 lowercase hexadecimal characters;
`libraryDirty` set to `false`; `packageVersion` of letters, digits, `.`, and `-`; and at least one `packageSha256`
entry, each a 64-character lowercase hexadecimal hash of a package named
`PandaBear.SharedKernel.<id>.<packageVersion>.nupkg`, with no two names that differ only in case. A `libraryRepository`, which is optional, must be `owner/name`. Evidence properties,
such as `linuxPackageConsumption`, are not checked. With `--library-root` it then checks, in order, that:

1. `sdk.version` and `sdk.rollForward` match in `<root>/global.json` and `<library-root>/global.json`, because the
   consumer builds the library's tools with its own SDK;
2. `--library-root` is the top level of a Git work tree;
3. its `HEAD` is `libraryRevision`;
4. `git status --porcelain` reports nothing.

Without `--library-root` the command reads no `global.json` and starts no Git: nothing is built from library source,
so there is no checkout whose revision or SDK could differ. The identity of the running tool then rests on the
SHA-256 hash that the consumer pins for the archive of the [prebuilt tool](#stage-with-the-prebuilt-tool). Every check
below applies on both paths.

With `--repository`, the command downloads the release's `candidate.json`, at most 1 MiB, on every run and requires
its `libraryRevision`, `libraryDirty`, `packageVersion`, and `packageSha256` to equal the pin's, so the cached
packages of a deleted or re-created release are refused; evidence properties may differ. It then downloads only the
packages missing from `--output`, at most 64 MiB each and 256 MiB in all, counted while they stream. With `--feed`, it
copies the missing packages from the directory and sends no request.

When at least one package is missing, the command first requests the release asset `candidate-packages.tar`, the one
archive of all packages that [`pack-candidate-archive`](#pack-candidate-archive) writes, so that a release is staged
with one download instead of one per package. The request follows the rules of every other download: HTTPS only, at
most five redirects, a timeout for each attempt, retries of 408, 429, and 5xx answers, and no credentials. The archive
counts toward the 256 MiB total while it streams, and a larger one fails the command. The archive is not trusted: the
command takes only regular files whose entry name is exactly a missing package of `packageSha256`, the first entry of
each name, at most 64 MiB each. It reads past every other entry without writing it: a name that is not listed, a name
with a directory, a link, a directory, or a device. A package from the archive is verified against its pinned SHA-256
hash exactly as a downloaded one is, and a mismatch fails the command; the package is not fetched again. An asset that
is not a tar archive also fails it.

The archive is optional. A release without it, which answers 404, is staged by downloading each package and nothing is
reported. An archive that cannot be downloaded, for example because the asset still answers 5xx after the last attempt
or a request times out, does not fail the command: standard error names the reason and the command downloads each
missing package on its own. Packages that the archive lacks are downloaded the same way.

Packages land in a staging directory beside `--output`, on the same volume, named `.<output name>.stage-<id>`. They
are verified against the pinned SHA-256 hashes there and only then move into `--output`. A package already in
`--output` is kept when its hash matches and refused otherwise; the command never overwrites it, and a concurrent run
with the same pin may move the same package first. The pin's exact bytes are written last, through a temporary file,
as `<output>/candidate.json`. Packages of other versions in `--output` stay. The staging directory is deleted when the
command ends; one older than a day, which an interrupted run left behind, is deleted when the next run starts, while a
concurrent run's newer one stays. A staging directory that cannot be deleted stays for a later run and does not fail
the command. Standard output reports how many packages were added and how many were already present.

#### Stage the candidates of several repositories

```text
dotnet tool run ci -- stage-candidate --pin .config/sharedkernel-candidate.json --pin .config/ai-candidate.json --output .local/sharedkernel-feed --forge github
```

A consumer of several repositories repeats `--pin`. Each candidate is checked against its own pin and comes from the
release of the `libraryRepository` that its pin names, or from `--feed`. Before anything is staged, the command refuses
two pins that provide the same package ID and two pins with the same file name. `--repository` and `--library-root`
name the source of one candidate, so they cannot be combined with several pins. The feed then holds each pin under its
own file name instead of `candidate.json`. A failure in one candidate leaves the verified packages of the ones before it.

#### Stage with the prebuilt tool

A release holds `tool-assets-linux-x64.tar`, which [`pack-tool-assets`](#pack-tool-assets) writes and which contains
the native `ci`, `inventory`, `repo`, and `secrets` executables and the SQLite library that `inventory` loads. Linux
x64 is the only platform with prebuilt tool files; a consumer on another platform
builds the tool from a checkout and passes `--library-root`, with the SDK rule above. The executable needs no .NET SDK
or runtime, so the consumer's `global.json` is independent of SharedKernel's. The consumer pins the SHA-256 hash of
the archive in a reviewed file, such as `.config/sharedkernel-tool-assets.sha256` with the one line
`<hash>  tool-assets-linux-x64.tar`, downloads the archive, checks the hash before extracting it or running anything
from it, and stages:

```sh
mkdir -p .local/sharedkernel-tools
curl --fail --location --silent --show-error --output .local/sharedkernel-tools/tool-assets-linux-x64.tar \
  "https://github.com/danigutsch/PandaBear.SharedKernel/releases/download/v<packageVersion>/tool-assets-linux-x64.tar"
(cd .local/sharedkernel-tools && sha256sum --check --strict ../../.config/sharedkernel-tool-assets.sha256)
tar -xf .local/sharedkernel-tools/tool-assets-linux-x64.tar -C .local/sharedkernel-tools
.local/sharedkernel-tools/ci stage-candidate --pin .config/sharedkernel-candidate.json --output .local/sharedkernel-feed \
  --repository danigutsch/PandaBear.SharedKernel
```

The first check of a download is `sha256sum` against the pinned hash, because
[`verify-tool-assets`](#verify-tool-assets) is inside the archive.
[Command-line tool guidance](../../docs/command-line-tools.md#staging-with-the-prebuilt-tool) explains each step.

### adopt-candidate

```text
dotnet tool run ci -- adopt-candidate --version 1.0.0-alpha.1.1 --repository danigutsch/PandaBear.SharedKernel --forge github --output .local/sharedkernel-feed
dotnet tool run ci -- adopt-candidate --version 1.0.0-alpha.1.1 --repository danigutsch/PandaBear.SharedKernel --forge github --output .local/sharedkernel-feed --force
```

Moves the repository at `--root`, a Git work tree, to the published candidate `--version`. Without `--force` it lists
what would change and writes nothing; with `--force` it writes, and it never commits. `--forge`, which is required, and
`--repository` name the release as for [`stage-candidate`](#stage-candidate): without `--repository` it is the
`libraryRepository` of the current pin, so the first adoption needs the option. `--output` is the local feed that the repository's
`NuGet.Config` maps `PandaBear.SharedKernel.*` to. The prebuilt `ci` of a release runs the command as well as the
installed tool does, so no SharedKernel checkout is needed; `git` and `dotnet` must be on `PATH`.

The files follow a convention, with one option for each part that a repository may lay out differently:

| Part | Convention | Option |
| --- | --- | --- |
| Pin | `.config/sharedkernel-candidate.json` | `--pin` |
| Central package versions | `Directory.Packages.props` at the root | none |
| Tool manifest | `.config/dotnet-tools.json` | none |
| Solution | the only `.slnx` or `.sln` file at the root | `--solution` |
| Publish profiles | every `Properties/PublishProfiles/<name>.pubxml` that Git lists, beside exactly one project file | none |

The command reads the release's `candidate.json`, checks it as `stage-candidate` checks a pin, and requires its
`packageVersion` to be `--version`. With `--force` it then works in this order:

1. It stages the packages in `--output` as `stage-candidate --repository` does, each verified against its SHA-256 hash
   in the release manifest before it enters the feed. A package that does not match stops the command here, before a
   file of the repository changes.
2. In `Directory.Packages.props` it replaces the version of the previous pin with the new one wherever it stands as a
   whole version, whether in a property or in a `Version` attribute. In `.config/dotnet-tools.json` it sets the
   version of every tool whose package ID starts with `PandaBear.SharedKernel.` and that no other pin provides, whatever version the entry had. Both
   files keep their layout, line endings, and encoding.
3. It runs `dotnet restore <solution> --force-evaluate`, then
   `dotnet restore <project> -p:PublishProfile=<name> --force-evaluate` for each publish profile.
4. It writes the release's `candidate.json`, byte for byte, as the pin. A pin that already has the release's
   `libraryRevision`, `libraryDirty`, `packageVersion`, and `packageSha256` is kept, with the evidence it records.

Each of the three files is replaced in one step, and the pin moves last, so a run that stopped halfway is completed
by running the command again for the same version, and a completed move leaves every file as it is when it is
repeated.

A consumer of several repositories keeps one pin for each, in one directory and with names that end in
`-candidate.json`, and moves one at a time with `--pin`. The command reads the other pins and leaves their packages and
tools as they are, also when they have the same version as the one that moves. It refuses a release that provides a
package of another pin, and a property in `Directory.Packages.props` that sets the version of packages of two pins. When
another pin still has the previous version, files that name it are not searched for.

`--force` stops before a file changes, with exit code 2, when:

- `Directory.Packages.props` names neither the version of the pin nor the new one, as after a stopped move to yet
  another version. The pin would otherwise vouch for packages that the lock files do not hold. Set the version by
  hand, then run the command again. A repository without a pin is not stopped; it gets the note below.
- the solution or a project file has a name that starts with `-` or `@`, or a publish profile has a name with a
  character other than a letter, a digit, `.`, `_`, or `-`. `dotnet restore` would read such a name as an option, a
  response file, or a further property.

The command reports on standard error, without failing, what the caller must look at:

- every regular file of at most 16 MiB that Git lists, tracked or untracked and not ignored, that still names the
  previous version as a whole version, such as a lock file outside the solution or a document. A link is not followed,
  a package file name such as `<id>.<version>.nupkg` does not count as naming the version, and a file that cannot be
  read is named instead;
- a `Directory.Packages.props` that names neither the previous version nor the new one;
- a `global.json` whose `sdk.version` or `sdk.rollForward` differs from the library's at the release's
  `libraryRevision`, which matters to a consumer that
  [builds the tool from source](../../docs/command-line-tools.md#building-the-tool-from-source). The command never
  changes `global.json`.

A consumer can run the command once the candidate it pins contains it; the first move to such a candidate follows the
steps the command performs, by hand.

### install-candidate-tools

```text
dotnet tool run ci -- install-candidate-tools --output .local/sharedkernel-feed --repository danigutsch/PandaBear.SharedKernel --forge github
dotnet tool run ci -- install-candidate-tools --output .local/sharedkernel-feed --repository danigutsch/PandaBear.SharedKernel --forge github --force
dotnet tool run ci -- install-candidate-tools --output .local/sharedkernel-feed --feed <packages> --tool PandaBear.SharedKernel.CI.Tool --tool-path <directory> --force
```

Installs or updates the tools that a .NET tool manifest declares, from the packages of the pinned candidate. The
manifest is `--manifest`, or `.config/dotnet-tools.json`, and the pin is `--pin`, or
`.config/sharedkernel-candidate.json`. Without `--tool` the command takes every tool whose package ID starts with
`PandaBear.SharedKernel.`; each `--tool` names one tool instead. The tools go to `--tool-path`, or to `~/.dotnet/tools`,
the directory of the account's global tools. `--output`, `--repository`, `--forge`, and `--feed` mean the same as for
`stage-candidate`.

Without `--force` the command changes no tool and no feed, sends no request, and prints one line for each tool that says
whether it is current or what would change. A tool is current when it has the pinned version, all its commands exist, and
its stored package has the pinned SHA-256 hash. The command exits with 0 when every tool is current and with 1 when one
is not. With `--force` it installs the tools that differ, a newer installed version included, and exits with 0. A run
that finds every tool current changes nothing.

Each package is staged as `stage-candidate` stages it, copied into a directory of the run, and verified there against its
pinned SHA-256 hash. `dotnet tool update` gets that directory as its only package source and an empty package cache, so
the NuGet configuration of the machine and an earlier build in the account's cache have no effect. `dotnet` runs without
the forge tokens of the environment, sends no usage data, and is stopped after five minutes.

The command refuses a `--tool` that the manifest does not declare, a manifest version that is not the pinned one, and a
tool that has no package in the pin. When a tool fails to install, the command continues with the next one and exits
with 2 at the end. An interrupted installation can leave its tool incomplete or absent; the next run with `--force`
repairs it. On Windows, a tool that is running cannot be replaced.

### pack-candidate-archive

```text
dotnet tool run ci -- pack-candidate-archive --candidate <candidate-directory>
```

Writes `candidate-packages.tar`, the one archive of a candidate's packages that a release publishes beside them and
that `stage-candidate --repository` downloads first. `--candidate` names the directory that holds `candidate.json` and
its packages. `--output` names the archive file; without it the archive is `candidate-packages.tar` in the candidate
directory. Both paths resolve from the current directory.

The command checks `candidate.json` as `stage-candidate` checks a pin, then verifies the SHA-256 hash of every package
that `packageSha256` lists. A missing package or a hash that does not match fails the command, and no archive is
written. The archive is an uncompressed tar, because packages are already compressed, of exactly the listed packages:
other files in the directory, such as symbol packages, are left out. Entries are in ordinal name order with mode 644,
owner and group 0, and the time 2000-01-01T00:00:00Z, so the same candidate always gives the same bytes. The archive
is written to a temporary file beside its target and moved into place once it is complete. Standard output reports
the path, the number of packages, and the size.

### pack-tool-assets

```text
dotnet tool run ci -- pack-tool-assets --input <directory> --output <directory> --version <package-version> --revision <sha> --platform linux-x64
```

Writes `tool-assets-<platform>.tar` and `tool-assets.json`, which a release publishes beside a candidate's packages so
that a consumer pins one SHA-256 hash and runs the published tool instead of building it. `--input` names a directory
of published tool files, files only; a subdirectory or an empty directory fails the command. `--version` is the
package version of the candidate, `--revision` the 40-character library commit the tool was built from, and
`--platform` the runtime identifier, such as `linux-x64`, which may hold lowercase letters, digits, and `-`. Paths
resolve from the current directory, and `--output` is created if it is missing.

The archive is an uncompressed tar of every input file in ordinal name order with owner and group 0 and the time
2000-01-01T00:00:00Z, so the same files always give the same bytes. A file that is executable for its owner is stored
with mode 755 and any other file with mode 644. The manifest records `libraryRevision`, `packageVersion`, `platform`,
the SHA-256 hash of the archive under `archive`, and the hash of each file under `files`. `candidate.json` and the
candidate's identity do not change. Both files are written beside their target and moved into place once complete.
Standard output reports the archive path and the number of files.

### verify-tool-assets

```text
dotnet tool run ci -- verify-tool-assets --manifest tool-assets.json --archive tool-assets-linux-x64.tar --sha256 <hash>
```

Verifies a downloaded archive. The archive must have the hash that `archive` in the manifest records for its file
name, and every file in it must match its hash under `files` with none missing or extra. `--sha256` is the hash a
consumer pinned, so that a consumer does not have to trust the manifest it downloaded; without it the archive is
checked against the manifest only. A mismatch fails the command and names the file.

The command is itself a file of the archive that a release publishes, so it cannot check the download that delivers
it. A consumer checks that download with `sha256sum` against its pinned hash
([Stage with the prebuilt tool](#stage-with-the-prebuilt-tool)); `verify-tool-assets` then also ties the archive to the
release's manifest and each file to its recorded hash.

### prune-prereleases

```text
dotnet tool run ci -- prune-prereleases --repository danigutsch/PandaBear.SharedKernel --forge github --keep 3 --protect 0.1.0-alpha.530.1
dotnet tool run ci -- prune-prereleases --repository danigutsch/PandaBear.SharedKernel --forge github --keep 3 --protect 0.1.0-alpha.530.1 --force
```

Keeps the newest prereleases of a repository and deletes the older ones. `--forge` is required and names the forge:
`github`, or the address of a Forgejo instance. `--repository` names the repository as `owner/name`, and `--keep`, from 1 to 10000, how many of the newest prereleases stay. `--protect`, repeated as needed,
names a package version without the `v` of its tag, such as `0.1.0-alpha.530.1` for the release `v0.1.0-alpha.530.1`,
whose prerelease always stays; protected prereleases do not count toward `--keep`. A protected version is a SemVer 2.0
version without build metadata, as consumers pin it. A protected version without a release writes a warning to standard
error and the run continues. The repository, the count, and the protected versions come only from the command line; the
tool holds no repository's policy.

Only published releases marked prerelease can be deleted; stable releases and drafts are counted and never touched.
Prereleases are ordered by their `created_at` date, newest first, and by release ID when two dates are equal; the
command does not parse versions. It reads every page of `GET /repos/<owner>/<name>/releases`, 100 releases a page and
at most 10000 releases, before it deletes anything. Standard output lists each prerelease as `keep` (`newest` or
`protected`) or `delete` with its creation date, then counts the ignored stable releases and drafts.

Without `--force` the command only previews: it sends `GET` requests and exits 0. With `--force` it deletes the listed
releases one at a time, newest first, with `DELETE /repos/<owner>/<name>/releases/<id>`, and writes `deleted <tag>` after
each. It never deletes a tag, so `v<version>` stays and the version is not reused. Deleting a release also deletes its
assets, `candidate.json` and the packages, and cannot be undone: a consumer pinned to a deleted version can no longer
stage it with `stage-candidate --repository`. Any answer but `204 No Content` stops the run at once, with exit code 2 and
a message that names the release and every release deleted before it; nothing is retried, and nothing further is
deleted. A failed list request stops the run before any deletion.

The `Prune prereleases` workflow (`.github/workflows/prune-prereleases.yml`) runs this command on manual dispatch only,
with the inputs `keep` (default 3), `protect` (space-separated versions, default empty), and `apply` (default off, which
previews); its job alone has `contents: write`.

### rerun-cancelled-run

```text
dotnet tool run ci -- rerun-cancelled-run --repository danigutsch/PandaBear.SharedKernel --run 12345678901
```

Reruns a cancelled GitHub Actions run that would leave a required check of a pull request cancelled. One push can start two
runs of a workflow on the same commit. When their concurrency group cancels runs in progress, one of them is cancelled, and
GitHub does not guarantee which. A required check
[reads only the newest run of a workflow](https://docs.github.com/en/pull-requests/how-tos/merge-and-close-pull-requests/troubleshooting-required-status-checks),
so when the newest one is the cancelled one, the success of the other does not count.

The command reads the run named by `--run` and reruns all of its jobs only when all of these hold:

- It is a `pull_request` run that was cancelled, and its head branch is in the repository, not in a fork.
- It is below its third attempt, so a run that keeps being cancelled does not loop.
- It is the newest run of its workflow on its head commit. A newer run decides the check, whatever its result.
- An older run of its workflow on that commit was still alive when it started. Without one, a person or a newer commit
  cancelled it, and it stays cancelled.
- Its head commit is still the head of an open pull request. This is read last, right before the rerun.

A run whose jobs were all skipped counts neither as the newer nor as the
older run. When both runs were cancelled, only the newest is rerun. A run that a person cancels while an older one is alive
looks like a cancelled duplicate and is rerun; the rerun stays cancelled when it is cancelled after the older run ended. If the older run is still in progress, the
rerun cancels it, as its result no longer counts.

Standard output says whether the run was rerun and why. A run that is left alone exits 0; a request that GitHub refuses
exits 2. The [reusable workflow](../../docs/ci/reusable-workflows.md#rerun-cancelled-duplicates) runs the command for every
cancelled pull request run.

### rerun-pull-request-runs

```text
dotnet tool run ci -- rerun-pull-request-runs --repository danigutsch/PandaBear.SharedKernel --sha 0123456789abcdef0123456789abcdef01234567 --workflow "PR Metadata" --workflow "SharedKernel validation"
```

Runs the required checks of a pull request again on the same commit. A required check
[reads only the newest run of a workflow](https://docs.github.com/en/pull-requests/how-tos/merge-and-close-pull-requests/troubleshooting-required-status-checks)
on a commit, and a rerun is a new attempt of the same run, so the rerun run stays the one that the check reads.

The command lists the 100 newest `pull_request` runs whose head commit is `--sha`, and for each `--workflow`, a workflow name
as its `name` key spells it, takes the run with the highest ID:

- A completed run is rerun with all of its jobs, whatever its conclusion and attempt.
- A run that is still queued or in progress is left to finish.
- A workflow without a run is an error: the command reruns the runs of the other workflows, then fails and names every
  such workflow. Close and reopen the pull request to start their runs.

`--sha` is the head commit of the pull request, 40 lowercase hexadecimal digits, not its merge commit. At least one
`--workflow` is required, and a name that is given twice counts once. Standard output has one line per run that says whether it was rerun. A run that is left to finish exits
0; a missing run, a command without `--workflow`, or a request that GitHub refuses exits 2. The
[reusable workflow](../../docs/ci/reusable-workflows.md#ci-rerun) runs the command when a pull request gets the `ci:rerun`
label.

### find-green-tree

```text
dotnet tool run ci -- find-green-tree --forge https://codeberg.org --repository owner/name --event push --sha 0123456789abcdef0123456789abcdef01234567 --context-prefix "check / test (" --github-output "$GITHUB_OUTPUT"
```

Decides whether the job of a push to a Forgejo repository can be skipped because a parent commit with the same Git tree
already passed the same check. A merge commit has the tree of the pull request's head when that head contains the tip of
its base, so the job would read the same files again.

| Option | Meaning |
| --- | --- |
| `--forge` | Required. The HTTPS address of the Forgejo instance, such as `$GITHUB_SERVER_URL`. `github` is refused: the command works only on Forgejo. |
| `--repository` | Required. The repository as `owner/name`, such as `$GITHUB_REPOSITORY`. |
| `--event` | Required. The event of the run, such as `$GITHUB_EVENT_NAME`. Any event but `push` runs the job. |
| `--sha` | Required. The full object ID of the pushed commit, such as `$GITHUB_SHA`. |
| `--context` | The status context that must have succeeded. Pass this or `--context-prefix`. |
| `--context-prefix` | The start of the status contexts that must all have succeeded. |
| `--github-output` | The step output file, relative to the root, that receives `skip` and `reason`. |
| `--root` | The checkout. Defaults to the current directory. |

Forgejo names a status `<workflow> / <job> (<event>)`, so the prefix `check / test (` covers a job for every event. End
the prefix with `(`: `check / test` also matches the job `test-all`.

The answer is `skip` only when all of this holds:

1. The event is `push`, and the checkout is at `--sha`.
2. A parent of the commit has the same tree. The parents are compared in order, and the first one with the same tree
   decides. Git reads the trees from the checkout, because the commit API of Forgejo does not return them. A checkout with
   `fetch-depth: 2` holds the parents; the default depth of 1 does not, and then the job runs.
3. At least one status of that parent matches the context, and every status that matches is `success`. The command reads
   every page of `GET /repos/<owner>/<name>/commits/<parent>/status`, which has the latest status of each context.

Everything else runs the job: another tree, a status that is missing, pending, skipped or failed, a Git run that fails, and a
request that fails, is refused, or takes more than a minute. The command exits 0 with either answer. It prints one line,
`skip: <reason>` or `run: <reason>`, and writes `skip=true` or `skip=false` and `reason=<reason>` to `--github-output`.
An invalid command line exits 1, and an output file that cannot be written exits 2.

Skip the steps of the job, not the job: a job that does not run reports no status, so a required check never arrives and the
next push has nothing to compare with.

```yaml
name: check
on: [pull_request, push]
jobs:
  test:
    runs-on: docker
    steps:
      - uses: actions/checkout@<commit>
        with:
          fetch-depth: 2
          persist-credentials: false
      - name: Find a parent that passed with this tree
        id: green-tree
        if: github.event_name == 'push'
        env:
          FORGEJO_TOKEN: ${{ secrets.GITHUB_TOKEN }}
        run: |
          dotnet ci find-green-tree \
            --forge "$GITHUB_SERVER_URL" --repository "$GITHUB_REPOSITORY" \
            --event "$GITHUB_EVENT_NAME" --sha "$GITHUB_SHA" \
            --context-prefix "check / test (" --github-output "$GITHUB_OUTPUT" \
            || echo "skip=false" >> "$GITHUB_OUTPUT"
      - name: Test
        if: steps.green-tree.outputs.skip != 'true'
        run: make test
```

The step treats a nonzero exit, such as that of an invalid argument or of a tool that did not start, as `run`: it writes
`skip=false` instead of failing the job, and the error stays in the log. Compare with `!= 'true'`, so a step that did not run
and left no output runs the tests too. Use the command only for a check whose
result depends on the tree alone, not on the event, the commit message, or the date. A push that is skipped takes over exactly
what the parent's run checked: a pull request run that tested only a part of the tree, or that succeeded without testing it,
gives the push no more than that.

### verify-restore-warnings

Classifies the NuGet warnings in the saved output of a `dotnet restore` run:

```sh
dotnet restore App.slnx --locked-mode 2>&1 | tee restore.log
dotnet tool run ci -- verify-restore-warnings --log restore.log --report restore-warnings.json
```

- Vulnerability advisories of every severity block: `NU1901` (low), `NU1902` (moderate), `NU1903` (high), and
  `NU1904` (critical). The command exits 2 and names each `<code> <package> <version>` once, however many projects
  repeat it. Update the package or record a reviewed exception. A restore that sets `NuGetAuditLevel` above `low`
  leaves the lower severities out of the log, so this command cannot see them.
- An audit that could not run blocks too, because it must not look like a clean audit: the restore passes, but nothing
  was checked against the advisories.
    - [`NU1900`](https://learn.microsoft.com/nuget/reference/errors-and-warnings/nu1900): NuGet could not get the
      vulnerability data from a source ("Error occurred while getting package vulnerability data"), or a source returned an
      advisory with an invalid severity ("has a known unknown severity vulnerability"). The second form names a package and
      is named `NU1900 <package> <version>`. The first names neither a package nor a source, and the rest of its text is an
      error message from the network or the feed, so it is named `NU1900 source`.
    - [`NU1905`](https://learn.microsoft.com/nuget/reference/errors-and-warnings/nu1905): a source in the `auditSources` of
      `NuGet.Config` did not provide vulnerability data. It is named `NU1905 source <name>` with the source name that NuGet
      quotes, or `NU1905 source` when the name has a character outside letters, digits, space, and `._:/-`, so credentials
      in a source URL are never copied. Microsoft suggests the same for builds: treat `NU1905` as an error "to cause build
      failures when vulnerability checks could not be performed".

  Restore again once the audit source answers, or record a reviewed exception for the rule and the `source` subject.
  NuGet raises `NU1905` only for `auditSources`; without them it audits against the package sources, and a source that
  provides no vulnerability data, such as a local folder, raises neither code.
- Every other NuGet warning stays advisory and is counted in the summary.
- `--summary <path>` appends a table of blocking and advisory counts, plus the blocking findings, so a pull request
  shows them without opening the log. Only the warning code, package id and version, and audit source name are copied
  from the log.
- `--report <path>` writes the totals as a warning report for `warning-summary`, also when the command fails.
- `--exceptions <path>` reads a [warning exception ledger](#warning-exception-ledger). Findings it covers count as
  accepted and no longer block; an expired exception is reported as a blocking `expired <rule> <scope>` finding.
- The log is read up to 16 MiB. The command starts no process and uses no network, and it does not change how the
  restore runs, so `--locked-mode` and the audit settings stay as the repository configures them.

### warning-summary

Renders the warning reports of several CI tools as one table of blocking, advisory, and accepted totals, followed by
the blocking findings. Run it after the verification steps, whatever their result, so a failed step still appears:

```sh
dotnet tool run ci -- warning-summary --report restore-warnings.json --report lint-warnings.json --summary "$GITHUB_STEP_SUMMARY"
```

A report is one JSON object that any step can write; `verify-restore-warnings --report` writes the first producer:

```json
{"tool":"NuGet restore","blocking":1,"advisory":2,"accepted":0,"blockingFindings":["NU1903 System.Foo 1.0.0"]}
```

- `tool` names the producer; reports of the same tool are refused. `blocking`, `advisory` and `accepted` are counts of
  findings that fail the check, stay visible, and are covered by a reviewed exception or baseline.
- `blockingFindings` names each blocking finding by a stable rule and subject. Advisory findings are only counted, so a
  legacy backlog never produces annotations or a long list.
- The command rejects unknown, repeated, or missing properties, negative counts, and a tool name or finding that has a
  character outside letters, digits, space, and `._:@+/-` (findings), so a report cannot start a table cell, line, or
  link in the summary. It reads each report up to 1 MiB, starts no process, and uses no network.
- `--summary <path>` appends to the file; without it the table goes to standard output. A missing or invalid report
  fails the command and writes nothing, so a step that did not run cannot look like a step that passed.

### warning-report

Writes the warning report of a step that has no log to classify, such as a linter or a test run. In GitHub Actions,
pass the step outcome (`steps.<id>.outcome`) through an environment variable:

```sh
dotnet tool run ci -- warning-report --tool "Markdown lint" --outcome "$MARKDOWN_OUTCOME" --report markdown-warnings.json
```

- `--outcome success` reports `--advisory <count>` advisory findings (default 0); `--outcome failure` also reports one
  blocking finding, `<tool> failed`. The command succeeds in both cases: the step itself already failed the job.
- Any other outcome, such as `skipped` or `cancelled`, fails the command and writes nothing, so a step that did not run
  cannot look like a pass in the summary.
- The tool name follows the same character rules as `warning-summary`, and each tool may appear once, so name matrix
  slices apart.

### Warning exception ledger

A JSON file kept with the configuration it excuses lists the reviewed exceptions. `verify-restore-warnings --exceptions`
reads it; later producers can reuse it.

```json
{"exceptions":[{"tool":"NuGet restore","rule":"NU1903","scope":"System.Foo","baseline":1,"rationale":"Upstream fix pending.","owner":"Dependency owners","expires":"2027-01-22"}]}
```

- `rule` is the first word of a finding. `scope` must match the start of the rest of the finding at a word or `/` boundary,
  so `System.Foo` covers `System.Foo 1.0.0` but not `System.FooBar 1.0.0`. With rule `NU1905`, scope `source nuget.org`
  covers `NU1905 source nuget.org` only and scope `source` covers every `NU1905 source <name>`; with rule `NU1900`, scope
  `source` covers `NU1900 source`.
- `baseline` caps how many findings the exception accepts; blocking findings are accepted before advisory ones. A finding
  above the cap or outside the scope keeps its classification, so a baseline cannot absorb new findings.
- `expires` is the last day (UTC) the exception counts. After it the exception accepts nothing and is reported as blocking
  until renewed or removed.
- Unknown or repeated properties, a baseline below 1, a blank or control-character rationale or owner, and a tool, rule, or
  scope outside the report character rules are rejected. The file is read up to 256 KiB.

### verify-commit-message

Checks that a message header is a Conventional Commit header of at most 100 characters with no surrounding whitespace,
and that every `BREAKING CHANGE` or `BREAKING-CHANGE` footer has a description. Pass exactly one source:

- `--event <path>` reads a GitHub `pull_request` event file: the title is the header and the body holds the footers.
  The PR metadata workflow runs it separately from source validation.
- `--file <path>` reads a commit message file as UTF-8, as git passes it to a `commit-msg` hook. Trailing whitespace
  is ignored, the `# ------------------------ >8 ------------------------` line that `git commit -v` writes ends the
  message, and lines that start with `#` after optional whitespace are comments. The first remaining non-blank line
  is the header. The check skips the `fixup!`, `amend!`, and `squash!` prefixes, each with its trailing space, that `git commit --fixup` and
  `--squash` write for `git rebase --autosquash`, so the subject after them must pass. A header that starts with
  `Merge`, `Revert`, or `Reapply` and a space, as git writes for merge commits, reverts, and reverts of reverts, passes.

Errors are fixed text and never repeat the title or message.

To check each local commit, save this hook as the file that `git rev-parse --git-path hooks/commit-msg` prints and
make it executable. That path follows `core.hooksPath`. When only the global Git configuration sets it, every
repository shares the path, so first set `core.hooksPath` in this repository to a directory of its own. Git runs hooks
from the top of the working tree, where `dotnet tool run` finds the tool manifest.

```sh
#!/bin/sh
exec dotnet tool run ci -- verify-commit-message --file "$1"
```

### plan-mutation-tests

```text
dotnet tool run ci -- plan-mutation-tests
```

Prints the jobs of a mutation run as one line of JSON, for a workflow matrix: an array with an object for each entry of
`mutation.configFiles`, or for each shard of a config that is split. An object holds `config`, `shard` (`<index>/<count>`, or
empty for a whole config), `name`, and `directory`, the folder of the config file. `--config` plans one entry.

A config is split when `mutation.shardSourceLines` is set and the project that it mutates has more source lines. The project is
the one that the config's `project` names among the `ProjectReference` items of the test project beside the config file. Its
`*.cs` files outside `bin` and `obj` count, without the file names that the config's `mutate` excludes, such as
`!**/AssemblyInfo.cs`. The files are put into as many shards as their lines need at that size, the largest file first, each
into the shard that is smallest so far, so the same files always give the same shards. A config whose `mutate` holds any
pattern other than `**/*.cs` and such exclusions is one job.

### record-test-durations

```text
dotnet tool run ci -- record-test-durations --evidence <directory>
```

Writes `.config/test-durations.json`, an object that maps each test project to its measured test time in whole seconds, for
`slices[].shardSeconds`. `--evidence` names a directory that holds the `test.log` files that `run` retains, in any depth, such as
the `validation-*-evidence` artifacts of a full run downloaded with `gh run download <run> -p 'validation-*-evidence' -D <directory>`.
A test project that a log reports as passed gets the seconds of that line, rounded up. A project that no log names keeps its
entry while its file exists. A log below a directory whose name holds the name of a slice with a `runner`, such as
`validation-windows-evidence`, is left out: the seconds size the shards of the slice that owns the test project. The command fails, and leaves the file, when no log names a passed test project of the checkout.

Record again after test projects change in duration: the shards follow the file, not the last run.

### verify-mutation-score

```text
dotnet tool run ci -- verify-mutation-score --reports TestResults/mutation-reports
```

Reads every `mutation-report.json` below `--reports` (the root by default) that sits in the `StrykerOutput` folder of a
config's directory, and prints a Markdown table with the score of each config: killed and timed-out mutants as a share of those
plus the survived and uncovered ones, cut to two decimals. The reports of the shards of one config are merged, and of several
runs in one place only the newest counts. `--config` checks one entry.

Three kinds of mutant stay out of the score. Ignored mutants and mutants that do not compile are not counted at all. Static
mutants, which sit in a static initializer, are counted under `Static, not judged`: the Stryker runner keeps one test host
across mutants, so their result says nothing about them. Exempt mutants are survived or uncovered mutants that the
`mutation.exemptions` file names:

```json
{
  "exemptions": [
    {
      "file": "src/Domain/Money.cs",
      "mutator": "String mutation",
      "original": "\"EUR\"",
      "replacement": "\"\"",
      "reason": "The text is a label in a debugger display."
    }
  ]
}
```

`mutator`, `original` and `replacement` are the values that the Stryker report shows for the mutant; an exemption covers every
mutant of the file that has all three.

The command fails with exit code 2 when a config has no report, when the reports of a split config leave mutants untested
because a shard did not finish, when a score is below its `mutation.minimumScores` entry, or when an exemption matches no
surviving mutant of a file that the reports cover.

### run-mutation-tests

```text
dotnet tool run ci -- run-mutation-tests
```

Runs Stryker.NET with each `mutation.configFiles` entry, in order, and stops at the first run that fails. `--config`
runs only the entry written exactly as `mutation.configFiles` lists it, such as
`tests/SharedKernel.Results.Tests.Unit/stryker-config.json`; a path that is not an entry fails before anything runs, so a typo
cannot skip a run unnoticed. `--shard <index>/<count>` runs one shard of the config that `--config` names, as `plan-mutation-tests` lists them: each source file of the shard is passed as `--mutate`, which replaces the config's own `mutate` list, so one large config can run as several jobs. A shard that the config does not have fails before anything runs, and a run without `--shard` mutates the whole config. The selected config files must exist before anything runs. Unless `<root>/TestResults/tools/dotnet-stryker/<strykerVersion>` already holds
`dotnet-stryker`, the command first runs `dotnet tool install dotnet-stryker --version <strykerVersion> --tool-path
<that directory>` from the root. The tool stays out of the tool manifest, so other tool restores never download it, and
later runs reuse the installed version. Each config then runs as `<tool path>/dotnet-stryker --config-file <file name>`
from the config file's directory, where Stryker writes its `StrykerOutput` reports. Standard output receives a `==>
<config file>` line before each run and the run's output when it ends; a failed run's output is in its failure message
on standard error.

## Exit codes

| Code | Meaning |
| --- | --- |
| 0 | Success. |
| 1 | Invalid command line, cancellation, an unexpected error, or a pending change in a preview of `install-candidate-tools`. |
| 2 | The configuration is invalid, a workflow pin is refused, or a run, local check (a failed lane, a lane that could not run with `--strict`, or nothing selected), generation, installation, coverage check, staging, candidate adoption, packing, fetching or uploading of image inputs, prerelease pruning (a missing token for `--force`, or a failed GitHub API request), the commit message check, or a mutation run failed, or `--root` is not an existing directory; the reason is on standard error. |
| 130, 143 | Ctrl+C or SIGTERM during start-up, or cleanup did not finish within 90 seconds. |

Ctrl+C or SIGTERM stops the running `git`, `dotnet`, `pwsh`, or `dotnet-stryker` process tree, then stops the services of
a `run` through their standard input, finishes the run's evidence, and exits with 1. A service that removes its container
needs about ten seconds for that. When this cleanup exceeds 90 seconds the tool exits with 130 or 143 instead, without
the rest of the evidence, and the closed input still tells a service to stop. A second Ctrl+C or SIGTERM does not shorten
the wait. A process that fails after the tool has observed Ctrl+C or SIGTERM counts as the cancellation. Error messages
on standard error escape control and format characters line by line, so text from files, processes, and the network
cannot drive the terminal.

## Security

The tool starts only `git`, `dotnet`, `pwsh`, and for `publish-image` `podman` and the rehearsal program that the caller
names, found in the absolute directories of `PATH` and never in the working
directory, or, for OpenAPI generation, the dotnet host that runs the tool, or the `dotnet-stryker` that
`run-mutation-tests` installs under `TestResults/tools`, and passes arguments as a list. A slice's service is a `dotnet run`
of the solution project that the configuration names, started without a GitHub token in its environment. A slice's `runner` is a
label of the configuration, which belongs to the tested revision: the workflow that reads `matrix` must accept only the labels
that its caller lists, or a change of the configuration could send a job to any runner of the repository. Slice,
target, browser, configuration, and MSBuild property values are restricted to names, so none can become an option or
another property. The pin check of `verify-workflows` starts no process, and its messages escape the workflow text they repeat. `select` and `coverage verify` pass `--base` to Git only when it is a hexadecimal object ID, so Git
cannot read it as an option, and escapes control characters in the changed paths that its reasons repeat. `verify-commit-message` starts no process. No command but `prune-prereleases`, `rerun-cancelled-run`, `rerun-pull-request-runs` and `find-green-tree` uses credentials. Every command
runs Git without a prompt, an askpass program, a forge token, or the inherited `GIT_*` variables, which could point it
at another repository, with bounded output, and stops Git after 30 seconds.

A service's values can be credentials, such as a connection string with a password. The service writes them to a ready file in
a temporary directory that only the current user can enter and that lies outside the execution directory. The tool
deletes the file as soon as it has read the values and the directory when the service stops, also when a signal cancels
the run. The values reach the test phase through the environment of the child
process and never through the arguments that failure messages print. Neither a value nor the ready file appears in the
evidence, the phase logs, or the messages, and the service's own output goes to log files that a service must keep free
of them.

`stage-candidate --repository` sends unauthenticated HTTPS `GET` requests to
`https://github.com/<owner>/<name>/releases/download/v<version>/<asset>`, which GitHub redirects to its release-asset
host, `release-assets.githubusercontent.com`. It follows at most five redirects and refuses one that is not HTTPS,
sends a `User-Agent`, and never sends an `Authorization` header or a token. Each request, with its redirects and body,
times out after five minutes. A 404 or another client error fails at once; 408, 429, and 5xx answers are retried, seven
attempts in all, after the `Retry-After` delay capped at 60 seconds, or after waits that double from one second to 32
seconds without it, 63 seconds together.
Integrity rests on the pinned SHA-256 hashes, not on the transport. The same holds for the prebuilt tool: its archive
is run only after `sha256sum` has matched it to the hash that the consumer pins, and without `--library-root` the
command starts no process.

`adopt-candidate` sends the requests of `stage-candidate --repository` and one more, also without credentials and
under the same HTTPS, redirect, retry, and timeout rules: the library's `global.json` of at most 1 MiB, from
`https://raw.githubusercontent.com/<owner>/<name>/<libraryRevision>/global.json`, or with `--forge <url>` from
`<url>/<owner>/<name>/raw/commit/<libraryRevision>/global.json`. That file is only compared, and only when the repository has a `global.json`; a
failed request is reported without stopping the command, while a `global.json` of the repository that is not valid
stops it before a file changes. `dotnet restore` then reaches the NuGet sources of the repository. The command
starts `git ls-files` and `dotnet restore` in the root and no other process.

`install-candidate-tools --force` sends the requests of `stage-candidate`, and none when every tool is current. It starts
`dotnet tool list`, `dotnet tool uninstall`, and `dotnet tool update` in the root and no other process.

`prune-prereleases` sends requests only to `https://api.github.com/repos/<owner>/<name>/releases`, built from the
validated `--repository`. It reads its token from `GH_TOKEN`, then `GITHUB_TOKEN`, as `gh` does, and never from an
argument; it sends the token as a `Bearer` `Authorization` header and never writes it. A preview works without a token
for a public repository; `--force` fails before any request without one. The token needs `contents: write` to delete
releases. Redirects are refused rather than followed, so the token never reaches another address, and each request
times out after a minute. A release list page is at most 16 MiB, and release tags are escaped before they are written.

`rerun-cancelled-run` sends at most three `GET` requests and one `POST` to `https://api.github.com/repos/<owner>/<name>`, with a
token found, sent, and protected as for `prune-prereleases`; it fails before any request without one. The token needs
`actions: write` and `pull-requests: read`. `--run` is a positive whole number, the branch name is escaped in the request address,
and the output holds run numbers but no text of the pull request.

`rerun-pull-request-runs` sends one `GET` request and at most one `POST` for each `--workflow` to
`https://api.github.com/repos/<owner>/<name>`, with a token found, sent, and protected as for `prune-prereleases`; it fails
before any request without one. The token needs `actions: write`. `--sha` is 40 lowercase hexadecimal digits, and the
output holds run numbers and the workflow names of the arguments, but no text of the pull request.

With `--forge <url>`, the address of a Forgejo instance, which must be an absolute HTTPS address without user information, a query, or a fragment,
`prune-prereleases` sends requests only to `<url>/api/v1/repos/<owner>/<name>/releases`, 50 releases a page and following
the `Link` header's `next` relation, at most 200 pages, with the token of `FORGEJO_TOKEN` as an `Authorization: token`
header; `--force` fails before any request without one. `find-green-tree` sends `GET` requests only to
`<url>/api/v1/repos/<owner>/<name>/commits/<parent>/status`, under the same address, paging, and redirect rules and with the same
token header, or anonymously without a token; it never writes the token, starts only `git`, and escapes the contexts that its
reasons repeat, so none can add a step output. `stage-candidate --repository --forge <url>` reads
`<url>/api/v1/repos/<owner>/<name>/releases/tags/v<version>` once, without credentials, and downloads each asset from the
`browser_download_url` that the release lists, under the same HTTPS, redirect, retry, and size rules as from GitHub.
The outputs and summaries of `select`, `run`, `verify-restore-warnings`, and `warning-summary` keep the GitHub Actions
file format, which Forgejo Actions also reads from `GITHUB_OUTPUT` and `GITHUB_STEP_SUMMARY`.
