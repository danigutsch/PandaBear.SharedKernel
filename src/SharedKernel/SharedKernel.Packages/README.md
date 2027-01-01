# PandaBear.SharedKernel.Packages

A model of the packages on a machine with validated names, versions, checksum pins, and package sets.
`dotnet syspackages` reads `.config/sharedkernel-packages.json`, compares installed packages with the
declaration, and checks update candidates against advisories and a minimum release age. A host can also
reconcile a declaration through execution ports it supplies. `ExternalAssetInstaller` installs the pinned release archives and
executables that `.config/sharedkernel-externals.json` declares. Targets .NET 11.

For an Ubuntu host, construct `AptBootstrap` with a read-only process runner and an approved privileged runner for the
same target. `Plan` accepts a `PackageSet` and reads the guest's dpkg database. `Apply` refreshes the configured apt
sources, resolves exact package identities, installs the missing requirements together and reads the database again.
A native requirement accepts the bare name or the guest’s native architecture qualifier. The read-only dpkg reader retains foreign architecture names. Applying a checksum pin downloads the repository-authenticated dependency closure into a private directory, checks the declared digest against the actual archive, and installs from those files with isolated sources and caches.

For a disconnected target, stage the binary packages and pass an `AptBundle` to `Apply`. The caller obtains the
package names, versions, architectures and checksums from an authenticated source. The provider verifies a private
copy of every staged archive against that lock. Apt resolves the declared requirements using only the verified local
archives and the installed package database. Dependencies retain their automatic-installation status. Both paths
forbid removals.

```csharp
using SharedKernel.Packages;
using SharedKernel.Processes;

var configuration = await PackagesConfiguration.Read(repositoryRoot, ct);
var inventory = new PackageInventory(new BoundedProcessRunner(), PathExecutableResolver.Default);

var plan = await inventory.Plan(configuration.Packages, ct);
foreach (var manager in plan.Managers)
{
    foreach (var change in manager.Changes)
    {
        Console.WriteLine($"{PackageManagers.Id(manager.Manager)}: {change}");
    }
}

var updates = await inventory.CheckUpdates(
    configuration.Packages, configuration.MinimumReleaseAge ?? MinimumReleaseAge.FromDays(7).Value,
    NetworkAccess.Allowed, UpdateSources.CreateDefault, ct);
```

- `PackagesConfiguration.Read` reads `.config/sharedkernel-packages.json` under a root (at most 1 MiB, no symbolic links) through
  `PandaBear.SharedKernel.ConfigurationFiles` (strict source-generated JSON). On Linux and macOS it refuses a file that
  [another account can change](#who-may-change-the-repository). It
  validates it: version 1, known manager IDs, `name` or `name=version` entries, one owner per package, and an optional
  `minimumReleaseAgeDays` from 0 to 3650, and the optional sections that `PackageSetup` applies. Any problem throws `InvalidOperationException` whose message names the file
  and the JSON path.
- `PackageConfigurationEdit.Open` reads the same file under the same rule and keeps its exact bytes. `EntriesFor` lists one manager's entries,
  `Prepare` validates a replacement list for that manager and returns the new file, or `null` when nothing changes, and
  `Save` writes it only while the file still matches the opened bytes, under a lock, through a temporary file that keeps
  the file mode. A file changed in the meantime throws `InvalidOperationException`; open the edit again.
- `ExternalsConfiguration.Read` reads `.config/sharedkernel-externals.json` with the same limits, without a check of owners and permissions, and returns a `Result`. `ReadTrusted` adds the check of [Who may change the repository](#who-may-change-the-repository) and throws instead. Every problem is an
  `invalid` error whose detail names the file, the JSON path, and the target of the entry. The
  [tool README](../../../tools/SharedKernel.Packages.Tool/README.md#external-asset-configuration) describes the format.
- `ExternalAssetInstaller` takes an `HttpClient`, an `IExecutableResolver`, the home directory, and the repository root. `Plan`
  reads only local files and lists the assets for this platform that differ from their pins; an asset whose target cannot be
  read or cannot take it carries a `Problem`, `WaitsForDecoder` tells that its declared format needs `xz` or `bzip2` and the program is missing, and `Replaces` tells whether something exists at the target. `Apply` installs what
  a new plan lists and plans again. It checks each download against its SHA-256 before anything reads it, and the extracted tree
  or executable against its own pin before it replaces the previous installation. An installed tree may also equal one of the
  `acceptedTreeSha256` values of its entry; a tree that was just extracted may not. The previous tree of an archive is kept beside
  the target and named in `ExternalAssetOutcome.Detail`; the caller or the user deletes it. A failed asset keeps its previous
  installation, has its reason in `ExternalAssetOutcome.Detail`, and does not stop the later ones;
  `ExternalAssetReport.IsComplete` means that the second plan is empty. `xz` and `bzip2` content is decoded by the external
  programs of these names, only after it passed its pin, with a limit on their time and output. Give the client a timeout above
  ten minutes, which is the installer's own limit for one download, and let it follow HTTPS redirects.
- `PackageInventory` takes an `IProcessRunner` and an `IExecutableResolver`. The host decides how to display its reports
  and which exit codes they map to. `Plan` lists each manager whose listing
  program is missing in `PackagePlanReport.MissingTools` and plans the others; each `ManagerPlan`
  carries its changes or the reason its installed list could not be read. `CheckUpdates` judges the declared, installed,
  unpinned cargo and npm packages, and with `includePinned` the pinned ones from their pin; other managers are `Unsupported`, pinned packages and packages the registry does not
  know are listed per `ManagerUpdates`, and a failed list or lookup gives that manager an `Error` and no decisions. It
  creates the `UpdateSources` only when there is a manager to check and disposes them before it returns.
  `PackageUpdatesReport.HasFailure` and `HasSkipped` tell a complete answer from a partial one. Error texts can carry
  tool or registry output; escape them before printing.
- `UpdateSources` bundles the advisory, release-date, and latest-version sources with the clock.
  `UpdateSources.CreateDefault()` builds `OsvAdvisorySource` and `RegistryReleaseSource` over one HTTP client from
  `PackageHttp.CreateHandler()` and contacts nothing until asked.
- `PackageName` and `PackageVersion` are value objects. `Create` returns a `Result` with a validation error that never
  repeats the input. Names and versions are kept exactly as written; versions only compare for equality, because
  ordering is specific to each package manager.
- `PackagePin.Create` takes a `PackageVersion` and an artifact checksum with a `sha256:` or `sha512:` prefix and a
  hexadecimal digest. `PackageRequirement.Pinned` carries the pin into proposed changes for programmatic callers.
  Installed-state commands expose versions. A matching version needs no version change and leaves artifact integrity
  unverified.
- `PackageSet.Create` snapshots requirements, checks that each package appears once, and orders them by name.
  `DeclaredPackages.SetFor` returns that immutable set for a manager. The declaration also checks ownership across
  managers.
- `IPackageReader` is the read contract. `AptPackageReader` (`dpkg-query`), `CargoPackageReader` (`cargo install --list`),
  `NpmPackageReader` (`npm ls --global --json`), `FlatpakPackageReader` (`flatpak list --system --app`), `SnapPackageReader` (`snap list`),
  `BrewPackageReader` (`brew list --versions`), and the WinGet reader of `PackageInventory` (`winget export` to a private temporary file) run their tool through
  `IProcessRunner` from `PandaBear.SharedKernel.Processes`, from an absolute path, without a shell, and in the `C` locale. A tool that cannot run, runs too long, exits non-zero, or prints a line that cannot be read is an error result whose message
  carries the first line of the tool's error output, never an empty list. Cancellation still throws. A package listed twice is an
  error. apt reports held packages as installed and a partly installed package as an error to repair. A
  Flatpak application without a version text is identified by its branch. The Flatpak reader lists the system
  installation only, which is where `SystemPackageInstaller` installs; a user installation is not read. The snap reader checks and skips the table
  header and lists base snaps such as `core24`. The brew reader treats a formula with more than one installed version as an
  error (run `brew cleanup`); empty brew output is an empty list. The WinGet reader
  accepts only the community source, gives every package the version `unknown`, and `PackageInventory` compares its identifiers without case.
- Hosts pass `BoundedProcessRunner` from the Processes package: a two-minute limit and a limit of 8 Mi characters on each
  of the standard output and the standard error it keeps. Output above the limit ends the process; a process that leaves its
  output open after it exits is an error, and cancellation kills it. Tests use a fake `IProcessRunner` and, where the tools
  exist, real processes.
- `PackagePlanner.Plan` returns the requirements that the installed packages do not meet, ordered by name: a missing
  package is an `Install`, a different installed version than an exact required one is a `ChangeVersion`. Extra
  installed packages are outside the declaration's scope.

- The manager-specific `UpdatePolicy.Decide` overload blocks affected candidates and holds a candidate until its version
  is known to be newer than the installed version and any review pin. Cargo and npm use SemVer precedence and ignore build
  metadata. A documented fix for the affected installed interval waives the release age. Other eligible candidates must
  meet `MinimumReleaseAge`. The original overload evaluates advisories and age for candidates that callers already
  ordered. Every result includes its reason and uses the caller's evaluation time.
- `AdvisoryVersionRange` records a SemVer interval from its introduction, inclusive, to its explicit fix, exclusive.
  Either bound can be absent. An advisory can also list exact affected versions. Reviewing a pin uses its version as
  a lower bound for the proposed change. `CheckUpdates` skips packages with exact declared pins unless `includePinned` is set.

- `IAdvisorySource`, `IReleaseDateSource` and `ILatestVersionSource` supply the policy's inputs. A failed, refused,
  oversized, or partial lookup is a failed `Result`, never an empty list, and every call takes a `NetworkAccess` that is
  `Denied` by default. `OsvAdvisorySource` (osv.dev) and `RegistryReleaseSource` (crates.io and npm) implement them over an
  injected `HttpClient` (build its handler with `PackageHttp.CreateHandler()`): HTTPS only, a time limit, a response size
  limit, no redirects, and an in-memory cache with expiry that never stores a failure. OSV matches the exact versions
  that are asked about and contributes supported SemVer introductions and fixes from the matching package record.
  Other range formats still use exact query membership. apt needs an OSV release such as `Debian:12`, and Flatpak is
  unsupported. `UpdatePlanner` finds candidates (a package the registry does not know is
  listed in `UpdateSearch.NotOnRegistry` and not checked), queries both versions of each, and returns decisions only when
  every other lookup succeeded. See the
  [advisory ADR](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/docs/adr/20261109-package-advisories.md).
- Source limits: OSV is asked in batches of 100 versions, follows `next_page_token` for at most 20 pages, and reads at most 1000 distinct
  vulnerabilities and 1000 listed versions per call. A result count that differs from the query count, a missing or unsafe identifier,
  any non-200 answer, or a record for another identifier fails the call; withdrawn records are left out. Each request is HTTPS to a
  fixed host with a 30-second timeout and a response cap of 8 MiB for OSV and 32 MiB for the registries; a redirect, an answer from
  another host, or an oversized body is an error. Names and versions are escaped per path segment, the `User-Agent` is the generic
  `PackageHttp.UserAgent`, and error messages carry neither response bodies nor request addresses. The cache holds at most 10 000
  answers.
- Severity, in order: `database_specific.severity` (`CRITICAL`, `HIGH`, `MODERATE` or `MEDIUM`, `LOW`), then the base score of a
  `CVSS_V3` vector (bands 9.0, 7.0, 4.0). CVSS v2, CVSS v4, Ubuntu priorities and anything unreadable count as `High`, so not knowing never
  understates an advisory.

The package manager readers and the OSV and registry sources stay in this package rather than in
`SharedKernel.Packages.<Provider>` libraries: the managers are a closed `PackageManagerKind` set that the configuration
format names, so a new manager changes this package either way, and none of them adds a package dependency a consumer
could avoid.

## Setup

`PackageSetup` brings a host to the whole declaration of `PackagesConfiguration`, in the order of `PackageSetupPhase`: vendor apt
repositories and their index, prerequisite apt packages, system Flatpak remotes, the apt, Flatpak, and snap packages, snap connections, and Nix;
then, after `sudo -k`, mise tools, the setup commands of `beforePackages`, the state of Homebrew, the other packages, PowerShell modules, and the setup commands of `afterPackages`. `PackageSetup.PhaseOf` names the phase of a manager's packages.

```csharp
var setup = new PackageSetup(configuration, new PackageSetupHost(
    PathExecutableResolver.Default, new BoundedProcessRunner(), new SystemProcessRunner(), CreateClient, homeDirectory, repositoryRoot));
var plan = await setup.Plan(ct);
var report = await setup.Apply(allowElevation: approved, ct);
```

- `Plan` reads only, never through `sudo`, and creates no HTTP client. `PackageSetupPlan.Steps` lists the pending steps with their
  privilege, `Problems` what a phase could not determine, and `Packages` the package plan.
  `UndeclaredHomebrewPackages` is information and never counts as pending. So are `HomebrewUpgrades` of `brew.reportOutdated` and `HomebrewUpgradesNotice`, which says why they could not be read. `Plan` with a `PackageManagerKind` covers one manager and the
  phases that prepare or use it.
- `PackageSetupHost.Platform` and `IsElevated` default to the current process. They select the Homebrew prefix and refuse WinGet outside
  Windows, and WinGet and Homebrew in an elevated process. A refused manager is in `MissingTools` with a `Detail`.
- With `brew.serviceOwner`, every `brew` command runs as that account through `/usr/bin/sudo -k -n -H -u`, and never as the caller. The changing ones go through
  `PackageSetupHost.RunWithInput`, whose default ends a process after one hour. They count as unprivileged, so `allowElevation` does not apply to them.
  `PackageSetupPlan.ExcludedHomebrewOwner` names the account of `brew.excludedOwner` when it owns the prefix. The Homebrew packages are then left out of the plan.
- `Apply` attempts each phase and plans again. `PackageSetupReport.IsComplete` means that every attempt succeeded and the second plan is
  complete and empty. A failed step does not stop later ones, but packages of apt, Flatpak, and Homebrew are not attempted while the
  declared sources of that manager are not in place, or Homebrew is not as declared. When `sudo -k` fails, the report has a failed step of the
  `Elevation` phase, no later program of the account is started, and `Remaining` covers only the phases before `Elevation`. With
  `brew.allowSudo` this also holds for the `sudo -k` after the Homebrew phase and after the packages of the account, and always for the one after each setup command.
  A canceled run also runs `sudo -k` before it throws `OperationCanceledException`; when that fails, it throws `InvalidOperationException` instead.
  Give the process enough time to end after a signal, because the cleanup starts only when the running program stopped.
- `PackagesConfiguration.Nix` is the declared `NixDaemonDeclaration`, or `null`. The `Nix` phase installs the pinned upstream release in
  multi-user daemon mode when the host has no Nix, keeps an existing `/etc/nix/nix.conf` across the installer, finishes an interrupted
  installation, and enables the daemon socket and the declared experimental features. It supports only Linux x64 with systemd; elsewhere a
  declared release is a problem of the plan. The installer inherits the standard streams of the host process and starts `sudo` itself. The
  [tool README](../../../tools/SharedKernel.Packages.Tool/README.md#nix) describes its files and limits.
- `setup.commands` runs declared programs as the account, never elevated. `Plan` and `Apply` run the program of `unless`, which the configuration
  chooses, and only `Apply` runs the one of `run`. Both must be programs that only the account or root can change. A check that cannot be read is a problem of the plan.
  `Plan` with a `PackageManagerKind` leaves them out. The
  [tool README](../../../tools/SharedKernel.Packages.Tool/README.md#setup-commands) describes when a command is needed.
- Elevated programs have fixed paths under `/usr/bin` and run through `/usr/bin/sudo` with a fixed environment. Root installs files only from a
  directory that it owns, after it verified there that they are regular files with the expected digest.
  `PackageInstallationPolicy.SearchPaths` applies to unprivileged programs only, never to `dpkg-query`, `flatpak`, and `snap`, which come
  from `/usr/bin`, and never to `brew`, which comes from its declared prefix. With a `brew` section, `pwsh` is also searched in
  `<prefix>/bin`, after the search paths and before `PATH`, when the account owns the prefix. A home directory that is the root of a file system means that it
  is unknown; declared search paths are then a problem of the plan.
- `Inventory` returns the inventory with the programs that the declaration selects. Use it instead of a `PackageInventory` over `PATH`
  when Homebrew, WinGet, search paths, or npm through mise are declared.
- The [tool README](../../../tools/SharedKernel.Packages.Tool/README.md#sources-prerequisites-and-tools) describes the format and every step.

## Convergence

`PackageConvergence.Run` previews current differences by default. A host can explicitly enable application and supply
`PackageApplyPorts` with executors and a privilege policy.

```csharp
var convergence = new PackageConvergence(inventory);
var preview = await convergence.Run(configuration.Packages, cancellationToken: ct);
var result = await convergence.Run(
    configuration.Packages, apply: true, ports: hostApplyPorts, cancellationToken: ct);
```

Each run starts with a fresh observation. Application requires that the installed list of every manager whose program exists
can be read; a manager without its program is skipped, and the run is incomplete. It follows package manager order,
then ordinal package-name order. An elevated step requires a dedicated executor and approval for its manager and exact
change. The report records the selected privilege and outcome for each change. A failed, unsupported, or denied change
leaves later independent changes eligible to run.

After application, the report includes the plan from a fresh installed-state check. The run is complete when every step
succeeds and that plan is empty. Retrying replans against the state that actually exists. An executor must also recheck
state at the execution boundary so a change already satisfied at that point is safe to repeat. For an installation with a
checksum pin, the executor must verify the artifact before installing it. Installed-state readers verify version convergence.

`SystemPackageInstaller` is the shipped executor for apt, snap, Flatpak, cargo-binstall, npm, Homebrew and WinGet. Its static `Classify`
says which changes need elevation and which it refuses, so a host passes it to `PackageApplyPorts` as both executors and
keeps its own approval of elevation:

```csharp
var installer = new SystemPackageInstaller(PathExecutableResolver.Default, new SystemProcessRunner(), configuration.Installation, homeDirectory);
var ports = new PackageApplyPorts(installer, SystemPackageInstaller.Classify, installer, (manager, change) => approved);
```

apt, snap and Flatpak run through `/usr/bin/sudo` from fixed paths with a fixed environment. The others run as the caller, without its forge tokens. cargo and npm require an exact version; Homebrew
and WinGet accept none. Used alone, the installer starts the `brew` and `winget` that its resolver finds, installs every Homebrew
package as a formula, does not check elevation, and leaves the cached credentials of `sudo` in place; `PackageSetup` adds the prefix, the environment, the casks, the refusals, and `sudo -k`. A checksum pin
is honoured for apt only, through `AptBootstrap`. `MisePackageTools.Select` finds the npm of the active mise installation;
use it as the resolver and `Wrap` the runners of both the inventory and the installer, so npm is read and installed through
`mise exec`. `PackageSetup` does this for a declaration and adds its search paths. `PackagesConfiguration.Installation` carries the declaration's choices.

`ExternalAssetsStep` and `PackagesStep` are the steps `externals` and `packages` of a `ConvergenceRun` of `PandaBear.SharedKernel.Convergence`:

```csharp
var externals = new ExternalAssetsStep(installer, await ExternalsConfiguration.ReadTrusted(root, ct));
var run = new ConvergenceRun([externals, new PackagesStep(setup, allowElevation: true), externals.AfterPackages()]);
```

`PackagesStep` needs a step named `externals` before it. `AfterPackages` returns the step `externals-decoded`, which installs the assets whose
content needs `xz` or `bzip2` while the program is missing (`ExternalAssetOutcome.WaitsForDecoder`); without it they fail in `externals`. The changes of a step share one run of the installer or the setup. `PackagesStep` runs the `unless` programs of `setup.commands` when it observes, and never reads the Homebrew upgrades.

The CLI offers `plan`, `apply`, `updates`, and a terminal `review` view with confirmed changes to the package declaration.

### Who may change the repository

The settings, the apt key files, and a Nix archive of the repository decide what runs through `sudo`. On Linux and macOS each of them, and
every directory from `/` down to it, must belong to the running account or root and must not be writable by the group or others. Above the root
of the repository a sticky directory, such as `/tmp`, is accepted when the running account owns the root. `PackagesConfiguration.Read` and
`PackageConfigurationEdit.Open` throw `InvalidOperationException` for the settings. `PackageSetup.Plan` and `Apply` do so for the other files,
before they start a program, and each step reads its file under the rule again. A checkout made with a umask of 002 is accepted when its group holds only your account, as on Ubuntu, and no access list gives another account a right. A group with other members is refused.

The path of the root must not lead through a symbolic link. Resolve it once, for example with `FilePaths.ResolveLinks` of
`PandaBear.SharedKernel.IO`, and pass the result to `PackagesConfiguration.Read` or `PackageConfigurationEdit.Open` and to `PackageSetupHost`, so
every read of a run sees the same repository. `PackageConfigurationEdit.Save` reads the settings under the rule again before it writes.

On Linux the directories stay open during the read. On macOS they are checked by path, so an exchange between the check and the opening of the
file is not excluded, and only the file is checked again after it is opened. Access control lists are not read. On Windows only links are
refused, because nothing there uses `sudo`. `PackagesConfiguration.ReadTrusted` and `ExternalsConfiguration.ReadTrusted` also require on Windows
that only the running account, administrators, and the system can change the file, its directory, and the root. The [tool README](../../../tools/SharedKernel.Packages.Tool/README.md#who-may-change-the-repository) has the details.

## Limits to know

- An empty list from a successful tool is a real answer ("nothing installed") but also what a tool prints when it reads the
  wrong home directory or prefix, as a service account might. Do not act on an empty list without a check that fits.
- apt names use `dpkg-query`'s `${binary:Package}`, which adds the architecture (`libc6:amd64`) when a bare name would be
  ambiguous. Requirements for such packages must use that qualified name.
- `UpdatePolicy` treats an empty advisory list as "no known advisories". A caller whose advisory feed failed must fail
  before it calls the policy; `UpdatePlanner` does that.
- OSV names Debian and Ubuntu packages by source package, so an installed apt binary package with another name matches
  nothing and looks clean. Map binary names to source names before an apt lookup.
- A registry's selected version can be older or have the same precedence as the installed version. The planner reports
  its policy decision for a different version and holds it when precedence does not establish an upgrade.
- A tap-qualified Homebrew name such as `user/tap/foo` is refused in the declaration, because `brew list --versions` prints only the
  short name. A formula and a cask with the same name make brew list the name twice, which is an error. A broken `brew` that prints
  nothing and exits 0 cannot be told from an empty installation; the brew format comes from Homebrew's documentation, not from a run.
- The readers run with `LC_ALL`, `LC_MESSAGES` and `LANG` set to `C` and without `LANGUAGE`, because the snap header is checked as
  English text.
- `npm ls` exits non-zero when the global tree has problems such as missing peers, even though it still prints a list; the
  reader reports that as an error.

## Hosts and steps

`PackageHost` holds the programs and the home directory of a host, and creates the setup and the asset installer for a repository.
`PackageSteps` returns the steps of both for a convergence run. `PackageReportWriter` prints plans and reports.
