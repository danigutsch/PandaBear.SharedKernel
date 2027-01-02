# Command-line tool guidance

This guidance covers every tool under `tools/`. Tool code holds no consuming application's policy, data, or defaults;
the consuming repository supplies them, as [Consumer configuration](#consumer-configuration) describes.

## Packaging

- Packaged tools set `PackAsTool`, a unique `ToolCommandName` without an extension, `PackageId`, and
  `PackageReadmeFile`, as described in [Create a .NET tool](https://learn.microsoft.com/dotnet/core/tools/global-tools-how-to-create)
  and the [pack target](https://learn.microsoft.com/nuget/reference/msbuild-targets#pack-target). Choose an unprefixed command name that is distinct from SDK commands.
- Executable tools live under `tools/` and libraries, analyzers, and generators under `src/SharedKernel`, whatever they
  do and whoever consumes them. `SharedKernel.Testing.CodeFixRunner` is a `PackAsTool` project, so it stays in `tools/`
  beside the analyzers it applies; its test project is `tests/SharedKernel.Testing.CodeFixRunner.Tests.Component`.
- Candidates pack every project below `tools/` and `tests/` that names a `PackageId`, unless it sets `IsPackable` or
  `PackInCandidate` to `false`. `SharedKernel.VaultManager.Tool` sets the second: it can be packed by hand, but
  candidates do not ship it.
- `SharedKernel.CI.Tool` and `SharedKernel.RepoConfig.Tool` also run from source before a candidate exists. CI builds
  each from a cone sparse checkout of `src` and `tools` on Linux and Windows, then runs it from outside the checkout, as
  [Running before a candidate is staged](#running-before-a-candidate-is-staged) describes. A change to a tool's
  project references needs no workflow or consumer change.
- Ship framework-dependent tool packages. Add
  [RID-specific, self-contained, or NativeAOT tool packages](https://learn.microsoft.com/dotnet/core/tools/rid-specific-tools)
  only when CI builds and consumes each claimed platform. NativeAOT packages build on the operating system they
  target. Include `any` for a framework-dependent fallback.
- Keep tools AOT- and trimming-compatible: `IsAotCompatible`, source-generated JSON, `[GeneratedRegex]`. A tool
  whose dependencies rule this out says why in its project file.
- Write the README per the [NuGet package README guidance](https://learn.microsoft.com/nuget/nuget-org/package-readme-on-nuget-org):
  what the tool does, prerequisites, installation, and usage. Add limits, exit codes, and security notes. Images
  use allow-listed absolute URLs.
- Installation maps the candidate feed in `NuGet.Config`: with the SDK pinned in `global.json`, `dotnet tool
  install` rejects `--add-source` when package source mapping is enabled. Local-tool examples put `--` before the
  tool's arguments, as in `dotnet tool run docs -- --help`, because `dotnet tool run` answers
  `--help` itself.

## Commands and parsing

- Build the command tree with [System.CommandLine](https://learn.microsoft.com/dotnet/standard/commandline/). It
  has no transitive packages on .NET 8 or later and supports trimming and AOT. The exception is
  `SharedKernel.CodeMetrics.Tool`, which a CI step runs: it parses its positional arguments by hand and exits 2 on
  bad usage, as its README describes.
- Follow the [design guidance](https://learn.microsoft.com/dotnet/standard/commandline/design-guidance):
    - Names are lowercase kebab-case.
    - Leaf commands are verbs. A command with subcommands only groups them.
    - Options are nouns that give the command parameters, never a different action. `--help` and `--version` are
      the exceptions.
    - Short aliases are rare. `-o/--output`, `-v/--verbosity`, and `-i/--interactive` keep their conventional
      meanings.
- Required options set [`Required = true`](https://learn.microsoft.com/dotnet/standard/commandline/syntax#required-options).
- Use System.CommandLine defaults for help, version, response files, POSIX bundling, and parse errors. A tool
  that changes a default explains why in a comment next to the change. Help names the root command after the
  assembly, such as `SharedKernel.Versioning.Tool`. An argument that starts with `@` names a
  [response file](https://learn.microsoft.com/dotnet/standard/commandline/syntax#response-files).
- Each action returns an `int` exit code. A command tree is either synchronous or asynchronous, never mixed.
- Parse errors exit with code 1, write the errors to standard error, and write help to standard output, except in
  `SharedKernel.CodeMetrics.Tool`. The README documents every other exit code.
- The GitHub App tool and the operator tools (Android, backups, inventory, secrets, service recovery, Umami retention, vault and workstation) share `ToolExitCodes` of SharedKernel.Processes:

  | Code | Meaning |
  | --- | --- |
  | 0 | The command did what was asked, and everything it checked holds. |
  | 1 | The answer is no: a difference, a failed check, or a change that was made and did not take full effect. Also a parse error, a canceled command and an unexpected error. |
  | 2 | There is no answer: the request was refused (invalid input, a missing credential or program, an account with the wrong rights), or the result cannot be known. |

  A run that judges several things exits with the highest code it reached, so 1 means that everything could be judged. A tool
  may add a code from 3 upwards and documents it in its README. The GitHub App tool does: it exits 66, 75, 77 or 78 for a
  credential, an unreachable GitHub, a refused request or invalid input, so that a scheduler can tell a failure that
  repeats from one that may pass.
- Ctrl+C and SIGTERM cancel the `CancellationToken` of an asynchronous action. Actions pass it to child
  processes, kill the child process tree when it is canceled, and wait for the tree to exit. Cleanup that must
  still run uses its own bounded token. `dotnet secrets run` stands in for the program that it starts, so it answers SIGTERM and SIGHUP with a SIGTERM to it, and
  kills the tree only after a grace period.
- A canceled action exits 1, except `dotnet repo security scan`, which exits 3 as the
  [security baseline](security-baseline.md#failure-handling) describes, and `dotnet secrets run`, which exits like `env` and `timeout`. When cleanup outlives
  [`InvocationConfiguration.ProcessTerminationTimeout`](https://learn.microsoft.com/dotnet/standard/commandline/how-to-parse-and-invoke#process-termination-timeout),
  the tool exits 130 for SIGINT or 143 for SIGTERM. Raise the two-second default only when cleanup
  needs longer. A signal that arrives before the handler is registered, during start-up, ends the
  process with the same codes.
- A tool whose action cleans up after a signal invokes with `InvokeUntilTerminated` of
  `PandaBear.SharedKernel.CommandLine`, never with `InvokeAsync`. System.CommandLine's own handler waits only for
  the task that the action has already returned: a signal that arrives while the action still runs its
  synchronous start, before its first incomplete `await`, exits 130 or 143 at once and abandons the cleanup.
  `InvokeUntilTerminated` cancels the token and waits the timeout from the action's first statement on.
- Child processes start only from fully qualified paths. A bare command name such as `git` resolves only in the
  absolute directories of `PATH`, as `PathExecutableResolver` does, never in the application directory, the working
  directory, or a relative `PATH` entry, so a checkout cannot supply the executable.
- A factory builds the command tree from injected environment, such as the working directory, a process
  runner, or a clock. Actions write to `ParseResult.InvocationConfiguration.Output` and `Error`.
- Tests parse and invoke the real tree through the factory, capture all output in one
  `InvocationConfiguration`, and set its `ProcessTerminationTimeout` to `null` so System.CommandLine registers
  no signal handlers in the test host. Caller tests parse every command line in workflows, scripts, and tool
  READMEs with the real tree. They do not read `docs/` prose, because documentation-only changes skip tests.
  Test projects keep System.CommandLine's text English with
  [`SatelliteResourceLanguages`](https://learn.microsoft.com/dotnet/core/project-sdk/msbuild-props#satelliteresourcelanguages).
- A command-line change updates every caller in the same change: CI workflows, scripts, documentation, tests,
  other tools, and consuming repositories. Consuming repositories adopt it with the tool package version that
  contains it.
- Secrets are never arguments.
- `--root` is the `SharedKernel.CommandLine` option, and `--repository` and `--forge` are the `SharedKernel.Forge`
  options, so every tool validates them the same way and prints the same messages. `--forge` names the forge that hosts
  `--repository`: `github`, or the HTTPS address of a Forgejo instance. No forge is the default: a command that works
  on more than one forge requires `--forge`, a command that works on one refuses the other, and only `dotnet forge`
  reads the forge from a Git remote. The [forge model](adr/20261227-forge-model.md) records the rule. `--root` defaults to the current directory, resolves a relative path from
  it, and refuses an empty value; a command that reads the root calls `GetExistingDirectory`, which fails with
  `--root is not an existing directory: <path>`, and only a command that creates the root reads it with
  `GetDirectory`.

## Behavior

These points follow [clig.dev](https://clig.dev/), which excludes full-screen terminal UIs; apply them to the
non-interactive commands and to how they start a UI.

- Primary and machine-readable output goes to standard output. Diagnostics, progress, and errors go to standard
  error.
- Exit with 0 on success and a documented non-zero code for each important failure mode.
- Prompt only when standard input is a terminal. Without a terminal, fail with a message that names the flag or
  input to use instead. A full-screen UI refuses to start without a terminal.
- Work that changes remote state or deletes data that cannot be restored requires `--force` when not
  interactive. A command may preview by default and act only with `--force`, which never skips validation.
- Disable color when `NO_COLOR` is set and not empty, when output is not a terminal, or when `TERM=dumb`.
  System.CommandLine colors its parse errors red when output is not redirected; tools keep that default.

## Consumer configuration

- A tool that applies consumer policy reads `<root>/.config/<tool-command>.json`, such as
  `.config/sharedkernel-repo.json`, where `--root` defaults to the current directory. No option names another
  configuration file. The exceptions are `dotnet docs`, which reads the file that `--config` names;
  `dotnet repo`, whose `security` commands read `.config/security-baseline.json`, whose roadmap commands
  read `roadmap/config.json`, whose `verify-action-pins` reads the manifest that `--manifest` names
  (`.github/action-pins.json` by default), and whose `verify-test-taxonomy` reads `.config/test-taxonomy.json`
  and, with `--github-project`, `.config/test-taxonomy-project.json`; and `dotnet browsermcp`, which reads
  `PLAYWRIGHT_MCP_*` environment variables.
- The file is strict JSON of at most 1 MiB with `"version": 1`. Property names are camelCase and match exactly;
  comments, trailing commas, and unknown or repeated properties are errors. Read it with
  `SharedKernel.ConfigurationFiles.JsonConfigurationFile` and a source-generated `JsonSerializerContext` that sets
  `UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow` and `AllowDuplicateProperties = false`. Errors name the
  file and the JSON path of the problem. A leading UTF-8 byte order mark is ignored.
- A command fails when the file lacks the section it needs.
- `dotnet ci select`, `run`, `local-check`, `openapi`, `coverage`, and `run-mutation-tests` read `.config/sharedkernel-ci.json`:
  the solution, the full-validation and documentation path patterns, the always-selected test projects, whether changed
  projects need covering tests, the test slices with their OpenAPI targets, Playwright browsers, and services, the OpenAPI
  targets, the changed-code coverage threshold, source patterns, symbol directories, and test ownership, and the `dotnet-stryker`
  version, Stryker config files, and the shards that split a large config file across jobs. The
  [CI tool README](../tools/SharedKernel.CI.Tool/README.md#configuration) describes the format and the selection rules.
- `dotnet repo verify-links`, `verify-references`, `verify-gherkin`, `dependency verify-license-exceptions`,
  `github sync-labels`, and `baseline verify` and `apply` read `.config/sharedkernel-repo.json`: the documentation
  files to scan for links, the tracked files to scan for issue references and the reasoned exclusions, the Gherkin
  rules, the license exceptions, the repository labels, and the repository baseline files, Git settings, and hooks. Tool engines stay generic: the
  baseline names no forge, owner, or host, and only allowlisted Git settings are accepted. `dotnet repo new` writes that file for a new repository. The
  [repo tool README](../tools/SharedKernel.RepoConfig.Tool/README.md#configuration) describes the format.
- `dotnet loadtest run` reads `.config/sharedkernel-k6.json`: the script and results directories, the container engine
  and digest-pinned image, and the scenarios with their script, base URL variable, forwarded environment variables,
  and optional host process. The [k6 tool README](../tools/SharedKernel.K6.Tool/README.md#configuration) describes
  the format.
- `dotnet forge train` and `stack` read `.config/sharedkernel-forge.json`: the Git remote and the trunk, the prefix of
  candidate branches, the batch size and wait, the Conventional Commits types that go first, the merge styles, whether a
  pull request must be up to date with its base, and whether pull requests without a branch are landed. The forge and
  the repository are read from the URL of that remote unless `--forge` and `--repository` are given. The
  [forge tool README](../tools/SharedKernel.Forge.Tool/README.md#configuration) describes the format.
- `dotnet sandbox doctor` optionally reads `.config/sharedkernel-sandbox.json`: the paths that the sandbox must
  not let a command read. Without the file it skips that check. The
  [sandbox tool README](../tools/SharedKernel.Sandbox.Tool/README.md#configuration) describes the format.
  `dotnet sandbox settings plan`, `apply`, and `verify` also read its optional `settings` section: the profile, the
  target settings file, and the entries to merge into the `sandbox` section of an agent settings file. They only add
  entries, preview unless `apply --force`, replace the file atomically, and refuse widening requests unless a flag whose
  name states the risk is passed. The
  [settings section](../tools/SharedKernel.Sandbox.Tool/README.md#settings) and the
  [ADR](adr/20261109-sandbox-settings.md) describe them. The probes, the configuration, and the format-independent
  plan live in the `SharedKernel.Sandbox` engine; the Claude Code settings file format and its atomic file store live
  in `SharedKernel.Sandbox.ClaudeCode`.
- `dotnet syspackages plan` reads `.config/sharedkernel-packages.json`: the packages that should be installed, per
  package manager. A package may have only one owner, so a name under two managers is an error. The
  [packages tool README](../tools/SharedKernel.Packages.Tool/README.md#configuration) describes the format. The optional
  `minimumReleaseAgeDays` (0 to 3650) is the default age for `dotnet syspackages updates`, which makes no network
  request unless `--allow-network` is given and skips pinned packages unless `--include-pinned` is given. `--manager <manager>` limits `updates` and `review` to one package manager. `dotnet syspackages apply` previews the installations and changes the machine
  only with `--execute`, with `sudo` only when `--allow-elevation` is given too. All elevated work comes first,
  and `sudo` forgets its cached credentials before an installer of the account starts. Homebrew and WinGet packages
  install without elevation, and WinGet is refused in an elevated process. A declared `brew.serviceOwner` runs `brew` as that account
  through `sudo` without a password, which needs its own sudoers rule and no `--allow-elevation`. The optional sections `sources`,
  `prerequisites`, `downloads`, `snapConnections`, `mise`, `brew`, `powershellModules`, `nix`, and `setup` declare what `apply` prepares around the
  packages: vendor apt repositories, Flatpak remotes, packages that provide package managers, pinned `.deb` files, snap connections,
  mise tools, the use of Homebrew, PowerShell modules, the Nix release, and
  [setup commands](../tools/SharedKernel.Packages.Tool/README.md#setup-commands), whose checks `plan` and the preview run too. `dotnet syspackages externals` reads
  `.config/sharedkernel-externals.json`: release archives and executables, each with an HTTPS address, the SHA-256 of the
  download, and the digest of the installed content. An archive can list further digests in `acceptedTreeSha256` for a tool that
  rearranges its own installed directory; they never apply to a fresh extraction. It previews by default and downloads and installs only with `--execute`.
- `dotnet secrets` reads `.config/sharedkernel-secrets.json`: the creation rules, each with a path expression, the exact
  recipients, and the least number of recipients. The tool hard-codes no policy, so the minimum is the consumer's. It
  previews by default and changes files only with `--force` (`edit` instead needs a terminal), never overwrites a file it
  creates, replaces an encrypted file only through a checked, atomic rename, and takes plaintext and identities only on standard input.
  `dotnet secrets identity check --single` exits 1 when the identity file does not hold exactly one identity,
  `dotnet secrets identity restore` exits 3 when the identity file already exists, and `dotnet secrets run` exits 125, 126 or 127 when
  it did not start the program.
  The [secrets tool README](../tools/SharedKernel.Secrets.Tool/README.md#configuration) describes the format.
- `workstation` reads `.config/sharedkernel-workstation.json`: one optional section per command group, for systemd user units,
  the AC power timeouts and the Hyper-V firewall of Windows, ufw, libvirt networks, `podman prune`, the GitHub CLI bridge, files of the home directory, private files with decrypted values, SSH client hosts, authorized
  keys, the SSH listener, a container engine reached through SSH, the settings and the health of a WSL distribution, files below `/etc`,
  dconf keys, the login shell and the groups of the account, systemd drop-in files with limits, marker files, and the microcode package for the processor.
  `private-files`, `git-credentials`, `ssh-client`, `authorized-keys`, and `wsl health --notify` take their protected document only on standard input.
  `git-keyring` reads no configuration: it is a credential helper of Git that keeps credentials in the Secret Service keyring of a Linux desktop session through `/usr/bin/secret-tool`.
  `git-token-file` reads none either: it answers Git with the token of the file that `--file` names, for one user of one address.
  `converge` runs every declared section that has a step, and the declared packages and release assets, in one fixed order. It decrypts
  the documents of `private-files`, `ssh-client`, `authorized-keys`, and `git-credentials` from the SOPS files that `documents` names, under the rules of `.config/sharedkernel-secrets.json`.
  `authorized-keys match` decrypts the declared keys in the same way, also with the root of the encrypted files that `--secrets-root` names, and compares them with the keys of a JSON object on standard input: it exits 0
  when both are the same set, 1 when they differ, which it also prints on standard output, and 2 when it cannot compare them.
  `plan` changes nothing and `apply` changes the machine; nothing runs through `sudo` without
  `--allow-elevation`, and `podman prune` previews without `--force`. The
  [workstation tool README](../tools/SharedKernel.Workstation.Tool/README.md#configuration) describes the format.
- `backups` reads `.config/sharedkernel-backups.json`: the pinned restic, the sources of the current machine, the list of the
  fleet's machines, plain or encrypted, and the scheduled task of Windows with the vault of its credential file. `catalog` also reads `.config/sharedkernel-backup-catalog.json`, and with `--inventory-stdin` a
  private inventory from standard input, of which `catalog check` prints only positions. Only `task apply` and `credentials apply` change the machine; each has a `plan` that shows what it would do. The
  [backups tool README](../tools/SharedKernel.Backups.Tool/README.md#configuration) describes the format.
- `phone` reads the optional `.config/sharedkernel-android.json`: the adb endpoints, the hardware serial, protected packages, the paths of Obtainium, the encrypted documents, and the
  exports of other apps. The [Android tool README](../tools/SharedKernel.Android.Tool/README.md#configuration) describes the format.
- Paths in the file are relative to the root and use `/`. They are never rooted, have no empty, `.`, or `..`
  segments, and resolve under the root without following symbolic links.
  Three groups of settings name places outside the repository, so each entry is absolute or starts with `~/`: `deniedReadPaths` of
  `dotnet sandbox`, which the tool only probes, the programs that `workstation` starts, and the programs, credential files, and roots of `backups`.
  The targets of the sections `homeFiles` and `privateFiles` of `workstation` and the directories of the section `captures` of `phone` are relative to
  the home directory instead.
- Path patterns match with `FileSystemName.MatchesSimpleExpression(pattern, path, ignoreCase: false)`. Regular
  expressions from configuration compile with `RegexOptions.NonBacktracking`, whose time grows only linearly with the input. They have no match timeout,
  because it would also count the time of other processes and fail on a busy machine.

## GitHub Actions

- Commands write GitHub Actions outputs and step summaries only to the files that `--github-output <path>` and
  `--github-summary <path>` name. Except for the `dotnet repo automation` steps, they do not read
  `GITHUB_OUTPUT` or `GITHUB_STEP_SUMMARY`.
- Workflows hand values to `run:` scripts through `env:`, never through `${{ }}` expressions inside the script.
  Pull request text reaches a command only through `--event "$GITHUB_EVENT_PATH"`.
- Workflows set a GitHub token only on the steps that call the GitHub API, as described under
  [Secrets](#secrets). Every `actions/checkout` sets `persist-credentials: false`.

## Skipping a tree that already passed

`dotnet ci find-green-tree` tells a workflow of a Forgejo repository that the job of a push can be skipped, because a parent
commit with the same Git tree has a green status for the same check. It writes `skip` and `reason` to `--github-output`
and exits 0 with either answer; whatever it cannot prove runs the job. A step sets the output, and the later steps read it:

```yaml
- name: Find a parent that passed with this tree
  id: green-tree
  if: github.event_name == 'push'
  env:
    FORGEJO_TOKEN: ${{ secrets.GITHUB_TOKEN }}
  run: |
    dotnet ci find-green-tree --forge "$GITHUB_SERVER_URL" --repository "$GITHUB_REPOSITORY" \
      --event "$GITHUB_EVENT_NAME" --sha "$GITHUB_SHA" \
      --context-prefix "check / test (" --github-output "$GITHUB_OUTPUT" \
      || echo "skip=false" >> "$GITHUB_OUTPUT"
- name: Test
  if: steps.green-tree.outputs.skip != 'true'
  run: make test
```

The step treats a nonzero exit, such as that of an invalid argument, as `run`: it writes `skip=false` instead of failing the
job. The checkout needs `fetch-depth: 2`. The [CI tool guide](../tools/SharedKernel.CI.Tool/README.md#find-green-tree) gives the
rules and their limits.

## Running before a candidate is staged

A consumer job that runs before its pinned candidate is staged, such as the job that stages it, has no installed
`dotnet ci`. On Linux x64 it stages with the prebuilt `ci` of a release, which also holds prebuilt `repo` and `secrets`
executables. On every other platform it builds the tool from SharedKernel source. The
[consumer recipe](ci/consumer-recipe.md) shows where these steps sit in the bootstrap and the CI of an application.

### Staging with the prebuilt tool

A candidate's release holds `tool-assets-linux-x64.tar` and `tool-assets.json`. The archive contains the native `ci`,
`inventory`, `repo`, and `secrets` executables and the SQLite library `libe_sqlite3.so`, which `inventory` loads from
its own directory; the manifest records the hash of the archive and of each file. Linux x64 is the only platform with
prebuilt tool files. Each executable is self-contained: it needs no .NET SDK or runtime, only the
[system libraries that .NET needs on Linux](https://learn.microsoft.com/dotnet/core/install/linux), which are glibc,
ICU, and, for HTTPS, OpenSSL. Nothing of SharedKernel is built with the consumer's SDK, so the consumer's `global.json`
is independent of SharedKernel's and no SharedKernel checkout is needed. The executables take the commands of
`dotnet ci`, `dotnet inventory`, `dotnet repo`, and `dotnet secrets`, such as `.local/sharedkernel-tools/repo check-tracked`;
`secrets` still runs `age`, `age-keygen`, and `sops` from `PATH`.

1. Pin the archive. Keep its SHA-256 hash in a reviewed file of the consumer repository, such as
   `.config/sharedkernel-tool-assets.sha256`, as one `sha256sum` line: `<hash>  tool-assets-linux-x64.tar`. The hash
   is the value under `archive` in the release's `tool-assets.json`; review it when the pin moves, as `candidate.json`
   is reviewed.
2. Download the archive from the release, without credentials.
3. Check the download against the pinned hash with `sha256sum` before extracting it or running anything from it.
   This first check relies only on the pinned hash and on `sha256sum` of the machine, not on the transport and not
   on `dotnet ci verify-tool-assets`: that command is inside the archive, so it cannot vouch for the download that
   delivers it.
4. Extract the archive and stage the candidate with its `ci`, without `--library-root`.

```sh
mkdir -p .local/sharedkernel-tools
curl --fail --location --silent --show-error --output .local/sharedkernel-tools/tool-assets-linux-x64.tar \
  "https://github.com/danigutsch/PandaBear.SharedKernel/releases/download/v<packageVersion>/tool-assets-linux-x64.tar"
(cd .local/sharedkernel-tools && sha256sum --check --strict ../../.config/sharedkernel-tool-assets.sha256)
tar -xf .local/sharedkernel-tools/tool-assets-linux-x64.tar -C .local/sharedkernel-tools
.local/sharedkernel-tools/ci stage-candidate --pin .config/sharedkernel-candidate.json --output .local/sharedkernel-feed \
  --repository danigutsch/PandaBear.SharedKernel
```

Without `--library-root`, `stage-candidate` compares no `global.json` and runs no Git. The pin still decides what is
staged: every package must match its `packageSha256` hash, and with `--repository` the release's `candidate.json` must
have the pin's `libraryRevision`, `libraryDirty`, `packageVersion`, and `packageSha256`. The pinned archive hash fixes
the bytes of the tool that performs those checks, as the checkout at `libraryRevision` does for a tool built from
source. A verified `ci` stages any pin, so the archive pin and the candidate pin may move separately; move them
together unless a release lacks the archive. Delete an archive whose hash does not match; never run it.

### Moving to another candidate

`ci adopt-candidate --version <version> --repository <owner/name> --forge github --output <feed>` moves a consuming repository to a
published candidate in one step: it takes the pin from the release's `candidate.json`, stages the verified packages,
sets the version in `Directory.Packages.props` and in the SharedKernel entries of `.config/dotnet-tools.json`, and
regenerates the lock files of the solution and of every publish profile. It previews unless `--force` is given, never
commits, and reports the files that still name the previous version and a `global.json` that differs from the
library's. The prebuilt `ci` runs it, so the move needs no SharedKernel checkout. The
[CI tool guide](../tools/SharedKernel.CI.Tool/README.md#adopt-candidate) describes the files it expects and the order
of its steps.

### Installing tools for an account

`ci install-candidate-tools --output <feed> --repository <owner/name> --forge github` compares the tools in `~/.dotnet/tools`
with the tool manifest and the pin of the repository, and exits with 1 when one differs. With `--force` it installs the
pinned versions from verified packages. A schedule or a setup step can run both. The
[CI tool guide](../tools/SharedKernel.CI.Tool/README.md#install-candidate-tools) describes the options and the checks.

### Building the tool from source

A consumer on a platform without prebuilt tool files builds the tool
from SharedKernel source at the pin's `libraryRevision`:

1. Check out that revision of `danigutsch/PandaBear.SharedKernel` at depth 1 into a directory of its own, with a cone
   sparse checkout of `src` and `tools` (add `.github` when the job also uses the repository's actions or action pin
   manifest). The cone holds every library a tool can reference, so it never changes when a tool gains an engine. Do
   not check out the whole revision on Windows: generated files under `samples/` and `tests/` pass the 260-character
   path limit. The [tool engines ADR](adr/20261115-tool-engines-and-thin-wrappers.md#rejected-alternatives)
   records the measurements.
2. Build inside that checkout with `dotnet build tools/<project> -c Release`, so SharedKernel's `global.json`,
   `NuGet.Config`, and the tool's lock file apply.
3. Run `dotnet run --project <checkout>/tools/<project> -c Release --no-build -- <command>`, and pass the checkout
   to `stage-candidate` as `--library-root`.

On this path the consumer builds SharedKernel's tools with its own SDK, so the consumer and SharedKernel pin the same
SDK version and roll-forward policy in `global.json`; `dotnet ci stage-candidate --library-root` refuses to stage a
candidate when they differ, or when the checkout is not clean at `libraryRevision`.

Jobs that run after staging install the candidate's tools from that local feed and run them with `dotnet tool run`.

## Engines and wrappers

A tool is a thin wrapper over an engine library, as the [tool engines ADR](adr/20261115-tool-engines-and-thin-wrappers.md)
decides. The engine, in `src/SharedKernel/SharedKernel.<Name>`, holds parsing, planning, validation, process and
forge clients, and rendering; it is host-agnostic, documented, and has PublicAPI files. The tool project in
`tools/SharedKernel.<Name>.Tool` holds only the System.CommandLine tree, wiring, output, and exit codes, and references
its engine with a `ProjectReference`; its package carries the engine assembly.

A consuming repository enforces the same split in its own tools with the
[command-line analyzers](../src/SharedKernel/SharedKernel.CommandLine.Analyzers/README.md): a tool project that references
`PandaBear.SharedKernel.CommandLine.Analyzers` gets `SKCLI001` for an HTTP request it sends itself and `SKCLI002` for a
type that is neither its entry point nor part of its command line.

Engines take their side effects as constructor-injected abstractions from `SharedKernel.Processes`: `IProcessRunner`
(with `SystemProcessRunner` for long-running children and `BoundedProcessRunner` for quick, limited queries) and
`IExecutableResolver` (with `PathExecutableResolver`). Diagnostics go to a `TextWriter` the host passes, which is
`InvocationConfiguration.Error` in a tool. Tests replace the abstractions with fakes.

Helpers that two or more tools call live in the library that owns the concept: `RepositoryPath` and `BoundedReader` in
`SharedKernel.IO`, `ControlCharacters` (with `EscapeLines` for multi-line messages) in `SharedKernel.InputNormalization`,
`CandidateManifest` in `SharedKernel.Versioning`, process execution, executable resolution, `ProcessTree`, and
`ProcessEnvironment` in `SharedKernel.Processes`, `JsonConfigurationFile` in `SharedKernel.ConfigurationFiles`,
`GitHubToken` and `GitHubApiClient` in `SharedKernel.GitHub`, the shared `--root` option (`RootOption`) in
`SharedKernel.CommandLine`, and the forge contracts that need no network (`ForgeKind`, `ForgeAddress`, `RepositoryName`,
and the `--repository` and `--forge` options, `RepositoryOption` and `ForgeOption`) in `SharedKernel.Forge`. Tools reference those
projects; they do not link source files from other directories.

A provider library depends on its feature core and on its platform base, such as `SharedKernel.GitHub` or `SharedKernel.Forgejo`, which
holds only client, authentication, and token concerns; a platform base never depends on a feature library, and a provider library
exists only for an implementation verified against the provider's current documentation and covered by tests.

The build refuses logic in a tool with the same two rules. Only `SharedKernel.Inventory.Tool` is excepted, by name in
`.editorconfig` and `.config/sharedkernel-repo.json`. Each wrapped tool and the libraries it wraps:

- `SharedKernel.PlaywrightMcp.Tool`: the `SharedKernel.PlaywrightMcp` engine.
- `SharedKernel.K6.Tool`: the generic `SharedKernel.LoadTesting` core and its k6 provider, `SharedKernel.LoadTesting.K6`.
- `SharedKernel.CI.Tool`: the forge-neutral `SharedKernel.CI` engine and its `SharedKernel.CI.GitHub` and
  `SharedKernel.CI.Forgejo` providers. `SharedKernel.Forgejo` is the Forgejo platform base, as `SharedKernel.GitHub` is
  GitHub's.
- `SharedKernel.RepoConfig.Tool`: the forge-neutral `SharedKernel.Repositories` core, its
  `SharedKernel.Repositories.GitHub` and `SharedKernel.Repositories.Forgejo` providers, and `SharedKernel.DevContainers`,
  which holds the dev container and rootless Podman host checks.
- `SharedKernel.CodeMetrics.Tool`: the `SharedKernel.CodeMetrics` engine.
- `SharedKernel.GitHubApp.Tool`: the `SharedKernel.GitHubApp` engine, over the `SharedKernel.GitHub` platform base.
- `SharedKernel.Forge.Tool`: the forge-neutral `SharedKernel.Forge` engine and its `SharedKernel.Forge.Forgejo` provider, over
  the `SharedKernel.Forgejo` platform base.
- `SharedKernel.VaultManager.Tool`: `SharedKernel.Vault` and its `SharedKernel.Vault.Bitwarden` and
  `SharedKernel.Vault.Keeper` providers. `SharedKernel.Vault.Workflows` holds the merge and the apply, and
  `SharedKernel.Vault.Review` the terminal windows of `review`.
- `SharedKernel.Secrets.Tool`: the `SharedKernel.Secrets` core and its `SharedKernel.Secrets.Age` and `SharedKernel.Secrets.Sops`
  providers, which run the local `age`, `age-keygen`, and `sops` programs. `SharedKernel.Secrets.Review` holds the
  terminal windows of `browse`.
- `SharedKernel.UmamiRetention.Tool`: the `SharedKernel.UmamiRetention` engine.
- `SharedKernel.Workstation.Tool`: the `SharedKernel.Workstation` engine, over `SharedKernel.Convergence`, and for `converge` also
  `SharedKernel.Packages`, `SharedKernel.Workstation.Documents`, `SharedKernel.Secrets`, and `SharedKernel.Secrets.Sops`, and for `guest-vm token` `SharedKernel.GitHubApp`.
- `SharedKernel.Android.Tool`: the `SharedKernel.Android` engine. The tool adds the encrypted documents of `SharedKernel.Secrets`.
- `SharedKernel.Backups.Tool`: the `SharedKernel.Backups.Restic` engine. `SharedKernel.Backups.Worker` is the program of its Windows task: it is
  published with NativeAOT for one machine, so it is neither a package nor a .NET tool.

## Secrets

- Read secrets from a terminal prompt without echo (`Console.ReadKey(intercept: true)`), from a file, or from
  standard input. Never from arguments or environment variables, which leak through process listings, shell
  history, and child processes. A GitHub token is the exception: commands that call the GitHub API read it from
  `GH_TOKEN` or `GITHUB_TOKEN`, as [`gh`](https://cli.github.com/manual/gh_help_environment) does, and a Forgejo token
  from `FORGEJO_TOKEN`. `dotnet forge` uses that variable only with `--forge`, which names the instance it is for, and otherwise
  the credential that git holds for the instance, read with
  [`git credential fill`](https://git-scm.com/docs/git-credential), so a workstation needs no variable. Every child process that needs no forge access starts without any of them, nor gh's GitHub
  Enterprise Server tokens `GH_ENTERPRISE_TOKEN` and `GITHUB_ENTERPRISE_TOKEN`, through
  `SharedKernel.Processes.ProcessEnvironment.RemoveForgeTokens`. `umami-retention` starts no child process and
  reads its connection string from a file or from `UMAMI_RETENTION_CONNECTION_STRING`, which container schedulers set from their secrets.
  `dotnet secrets run` sets one variable for a program that accepts its credential in no other way, and passes on only listed variables. It takes the
  value from an encrypted file, or from a password vault through standard input with `--value-stdin`.
- Do not use `SecureString` ([DE0001](https://github.com/dotnet/platform-compat/blob/master/docs/DE0001.md)).
  Keep secret bytes in arrays you own and clear them with
  [`CryptographicOperations.ZeroMemory`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.cryptographicoperations.zeromemory).
  Strings cannot be cleared, so keep plaintext lifetimes short.
- Create secret files with `FileMode.CreateNew` and
  [`UnixCreateMode`](https://learn.microsoft.com/dotnet/api/system.io.filestreamoptions.unixcreatemode) set to
  owner read and write. Write a temporary file and move it into place so a replaced file never keeps wider
  permissions.
- Exception messages, logs, reports, and `ToString()` output never include secret values. See the
  [OWASP Secrets Management Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Secrets_Management_Cheat_Sheet.html)
  for memory dumps and wider handling.

## Terminal UIs

- Use Terminal.Gui's instance model from its
  [application documentation](https://github.com/tui-cs/Terminal.Gui/blob/develop/docfx/docs/application.md):
  `using IApplication app = Application.Create().Init();`, `app.Run(...)`, and `Runnable<TResult>` for dialogs
  that return values. Do not use the static `Application` members.
- Read the [release notes](https://github.com/tui-cs/Terminal.Gui/releases) before upgrading; minor versions
  contain breaking changes.
- Keep UI state and behavior in plain classes without Terminal.Gui dependencies, and unit test them directly.
- Test views headlessly with [input injection](https://github.com/tui-cs/Terminal.Gui/blob/develop/docfx/docs/input-injection.md):
  `Application.Create(new VirtualTimeProvider())`, the ANSI driver, `InjectKey`, and virtual time instead of
  sleeping. Assert on state and events, not screen text.
- Headless view tests set the environment variable `DisableRealDriverIO=1` and replace the driver's clipboard with
  `FakeClipboard`. Terminal.Gui 2.5.0 otherwise attaches to the controlling terminal through `/dev/tty`, even when
  standard input and output are redirected, and uses the system clipboard.
- Every action is reachable from the keyboard. Secret values are masked until the user reveals them.

## Adding a tool

1. Create the engine `src/SharedKernel/SharedKernel.<Name>` in the `SharedKernel.<Name>` namespace, with PublicAPI files,
   a README, and a lock-file decision (a generic core plus one `SharedKernel.<Name>.<Provider>` library per verified
   provider, as the [tool engines ADR](adr/20261115-tool-engines-and-thin-wrappers.md) decides), and `tools/SharedKernel.<Name>.Tool` in the `SharedKernel.<Name>.Tool` namespace,
   with the packaging properties above, an unprefixed command name, the
   `PandaBear.SharedKernel.<Name>.Tool` package ID, and a `ProjectReference` to the engine. Add them and
   `tests/SharedKernel.<Name>.Tool.Tests.Component` to `SharedKernel.slnx`.
2. Keep `PackInCandidate` unset, so candidates pack the project and candidate consumption
   installs it and runs the installed command with `--help` on Linux and Windows.
3. Add System.CommandLine's `DiagramDirective` to the root command, so consumer caller tests can parse command lines
   with `[diagram]` without running them.
4. Write the packed README, and add the test project to the `windows` slice of `.config/sharedkernel-ci.json` when
   consumers run the tool on Windows.

## C# code metrics

The [code-metrics tool](../tools/SharedKernel.CodeMetrics.Tool/README.md) produces a per-type JSON report of outgoing coupling and shared-state cohesion for a selected project and target framework. Use the same .NET tool manifest locally and in CI.
