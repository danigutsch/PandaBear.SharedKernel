# Release policy

All packages remain preview (prerelease) until stable artifacts are separately authorized. Source is public. Preview candidates are the hashed `candidate-packages` CI artifacts; verify their revision and SHA-256 identities before consumption. Publishing a candidate of `main` as a GitHub prerelease is standing practice and needs no approval. NuGet registry publication, stable packages, stable tags, and stable releases each need separate authorization.

Consuming repositories take a candidate from its GitHub prerelease, `v<packageVersion>`, which holds the candidate's packages and manifest, `candidate.json`, unchanged. A consumer pins that manifest and stages the packages with `dotnet ci stage-candidate --repository`. The release also holds the native tool files that `dotnet ci pack-tool-assets` writes for Linux x64, `tool-assets-linux-x64.tar` with the `ci`, `inventory`, `repo`, and `secrets` executables and `tool-assets.json`; a consumer pins the SHA-256 hash of the archive, checks a download with `sha256sum` before running anything from it, and stages with that `ci` [without a SharedKernel checkout or a matching SDK](command-line-tools.md#staging-with-the-prebuilt-tool). A consumer on another platform builds the tool from a checkout of the pinned revision with the same SDK. They are separate files, so the candidate and its manifest stay package-only. The [prerelease agent skill](../.agents/skills/prerelease/SKILL.md) gives the steps in order, from merging to recording consumption evidence.

## Automatic prereleases

A push to `main` that changes packages publishes its candidate. After every validation result is successful, including the Linux and Windows consumption, the `publish-prerelease` job of the same run checks the candidate against the commit and the recorded SHA-256 hashes, writes `candidate-packages.tar`, attests the build provenance of every file, and creates the prerelease `v<packageVersion>` at that commit. It publishes the files of the `candidate-packages` artifact byte for byte. Pull requests, forks, scheduled runs, and manual dispatches publish nothing, and neither does a change that packs no candidate.

Verify where a downloaded file was built before trusting it:

```text
gh attestation verify <file> --repo danigutsch/PandaBear.SharedKernel --signer-workflow danigutsch/PandaBear.SharedKernel/.github/workflows/ci.yml
```

A run that waits while a newer push arrives can be replaced by the newer run, so not every commit has a prerelease. GitHub refuses to create a release at a commit whose workflow files differ from those of the current `main`; the job then fails, and the next package-affecting push publishes. To publish again after any failure, rerun all jobs: the version holds the run attempt.

## Trying a preview candidate

Packages are not published to NuGet.org yet; use a validated preview candidate from a [successful build](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml).

Download the unchanged `.nupkg` files and `candidate.json` from a candidate's GitHub prerelease, `v<packageVersion>`, or from the `candidate-packages` artifact of a successful CI run on `main`, into a local feed directory. NuGet registry publication and stable promotion remain deferred. Verify the clean source checkout matches the manifest revision and every package SHA-256 matches the trusted candidate manifest before consumption. Replace the placeholders below with that candidate's version and directory:

```text
dotnet add package PandaBear.SharedKernel.Results --version <preview-version> --source <candidate-feed>
```

Package IDs start with `PandaBear.SharedKernel.`; C# namespaces, like assemblies and projects, start with `SharedKernel.`.

## Prerelease retention

Publication deletes nothing, so prereleases accumulate until someone prunes them; pruning stays manual because it must know every consumer pin. A pruning keeps only the newest prereleases and the protected consumer pins. The manually dispatched `Prune prereleases` workflow runs `dotnet ci prune-prereleases`, which keeps the newest `keep` prereleases (default 3) by creation date plus every version named in `protect`, the package versions that consumers pin, and deletes the other GitHub prereleases. It previews unless `apply` is set. Stable releases and drafts are never touched, and tags always stay, so a deleted version keeps its `v<version>` tag and is never reused. Deleting a release deletes its packages and `candidate.json` permanently: a consumer pinned to a deleted version can no longer stage it with `stage-candidate --repository` and must move to a kept candidate, or keep its own copy of the packages and stage them with `--feed`. Before applying, list every consumer pin in `protect`. The [CI tool guide](../tools/SharedKernel.CI.Tool/README.md#prune-prereleases) describes the command.

## Candidates and versions

Successful package-affecting changes on main produce `<target>-alpha.<run>.<attempt>` candidates. Pull requests validate candidate artifacts before merge. Repository documentation-only changes skip packing; a README inside a package project remains an artifact input. Unknown history and uncertain inputs select full validation. Nightly validation covers the complete library and package consumers.

Use the C# `calculate` command. Prerelease builds follow the target-version convention: the version core names the release the previews lead to, and only the prerelease identifier advances between candidates. Without a reachable `v*` tag the target is the initial development version `0.1.0`. When the latest reachable `v*` tag is a prerelease, its version core is the fixed target, whatever the commit types since then. After a stable tag, the highest Conventional Commit impact since that tag selects the next target on each run until a prerelease tag fixes it. Breaking changes remain documented and reported in `release_impact`. Moving to a new target is a deliberate release decision recorded by a new prerelease tag. A run identifier is required so preview calculation never emits a stable identity. A produced preview version keeps its identity and is never overwritten. Stable calculation releases the same target core, applying a Conventional Commit bump only after a stable tag; the reusable SemVer calculator always applies the bump. A stable release requires separate authorization.

CI appends workflow run number and attempt as an ordered prerelease identifier. Build metadata alone does not distinguish NuGet identities. One coordinated package version describes the release; unique candidate identifiers distinguish artifacts without incrementing the release core for every build.

## Immutable validation

Build once per version and retain exact packages, symbol archives, candidate manifest, revision, and SHA-256 hashes. Never overwrite an existing package version. Validate ordinary packages through isolated restore/locked restore/build/run checks and tools through installation. The Windows job consumes the same artifacts produced on Linux; keep platform and NativeAOT evidence separate and mark unavailable evidence pending. A manual dispatch with `candidate_version` stages that version from its GitHub prerelease and consumes it unchanged on Linux and Windows, uploading a `consumption.json` per platform. A consumer records those results in its pin with `dotnet release merge-evidence --candidate <pin> --evidence <consumption.json>...` instead of editing the pin by hand; the release manifest stays unchanged.

When reviewing an upgrade between previews, supply both `candidate_version` and `baseline_candidate_version` to the
manual validation workflow. Choose different versions for the baseline and candidate. The workflow compares the exact
published archives with [`dotnet release compare-candidates`](../tools/SharedKernel.Versioning.Tool/README.md#compare-archived-candidates)
and retains `api-comparison.json` as a separate artifact. The report names both candidates and lists any differences for
consumer review. A comparison with differences is complete. Missing archives, an invalid manifest, or comparison tool
failure fails the requested comparison and retains a separate failure status. Link the report in release notes beside
the build, CLI, generator and consumer validation evidence. Stable promotion continues to use its own API baseline and
authorization.

CI calculates only prerelease candidates, including on manual dispatch; there is no stable-preparation input. Do not create stable packages, tags, or releases now. Generic CLI stable-version capabilities remain available for future separately authorized work. A future stable identity needs its own artifacts and validation; never relabel a prerelease archive.

When drafting prerelease notes, use
[`dotnet release compare-candidate-dependencies`](../tools/SharedKernel.Versioning.Tool/README.md#compare-dependencies-in-archived-candidates)
against the retained baseline and new candidate archives. It verifies both manifests and reports changes in NuGet
dependency groups and bundled tool runtime libraries. Record material dependency changes in the release notes.

## Channels, promotion, and support

The only release channel is the preview candidate: a prerelease version that signals an unstable API under [SemVer](https://semver.org/) and that NuGet resolves only when a consumer opts in. Stable packages form a second channel that does not exist yet.

A candidate becomes stable only when all of these hold: the same hashed artifacts are consumed on Linux and Windows, including NativeAOT; the API compatibility and breaking-change gates pass; one consumer compatibility run is recorded with `dotnet release verify-consumer`; and the repository owner separately authorizes the release.

Preview candidates promise no compatibility with one another. Deliberate breaks are marked as breaking in Conventional Commit history, and earlier candidates and their evidence are kept for rollback within the [prerelease retention](#prerelease-retention). The first stable release defines the public API and is versioned `1.0.0`: record a prerelease tag whose version core is `1.0.0` before it, so the calculated target follows.

The repository owner owns support for every released version. [Security support](../SECURITY.md) follows the same channels.

## API and source compatibility

C# namespaces follow their project and assembly names, `SharedKernel.*`; command names and `PandaBear.SharedKernel.*` package IDs retain their documented identities. The [namespace decision](adr/20261124-sharedkernel-namespaces.md) records why namespaces and package IDs differ. Preserve API compatibility and breaking-change gates and mark deliberate breaks in Conventional Commit history. Keep previous candidates and evidence for rollback, as the [prerelease retention](#prerelease-retention) allows.

Release tooling is documented in [trying a preview candidate](#trying-a-preview-candidate) and the [versioning tool guide](../tools/SharedKernel.Versioning.Tool/README.md). Release preparation itself does not authorize registry publication.

References: [library versioning](https://learn.microsoft.com/en-us/dotnet/standard/library-guidance/versioning), [NuGet versions](https://learn.microsoft.com/en-us/nuget/concepts/package-versioning), and [package authoring](https://learn.microsoft.com/en-us/nuget/create-packages/package-authoring-best-practices).
