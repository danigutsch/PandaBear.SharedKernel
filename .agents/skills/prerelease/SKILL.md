---
name: prerelease
description: Use when merging several SharedKernel pull requests in a row, taking the candidate of a main run, publishing a GitHub prerelease, writing its release notes, moving a consuming repository's pin to a new candidate, recording Linux and Windows consumption evidence with merge-evidence, or pruning prereleases.
license: See repository LICENSE.txt
---

# Release a candidate and move consumers to it

The release rules are in [Release policy](../../../docs/release-policy.md). This skill gives the order of the steps and the
checks between them. Every step that publishes something (merging, creating a prerelease, pruning) needs the repository
owner's go-ahead for that step: approval of one prerelease does not cover the next.

## 1. Pull requests

- The PR title becomes the squash commit header, so it must be a Conventional Commit header of at most 100 characters.
  PR Metadata fails otherwise.
- Open the PR ready for review, not as a draft. Marking a draft ready starts CI again.
- The owner merges with `gh pr merge <n> --squash`, without `--admin`. `main` requires `SharedKernel Validation` and an
  up-to-date branch. When another PR merged first, bring the branch up to date (`gh pr update-branch <n>`) and wait
  for its CI again. Two PRs that are green on their own can still break `main` together, for example when one renames
  a type the other uses. An `--admin` merge skips both rules, so keep it for emergencies.

## 2. Take the candidate

1. Wait for the `SharedKernel validation` run of the push to `main` to succeed. It builds the candidate
   `<target>-alpha.<run>.<attempt>`. A push that only changes documentation skips packing and has no candidate.
   The `candidate` job packs the packages and the `candidate-tools` job the prebuilt tool files; the run fails when
   their versions differ. The version holds the run attempt, so when either job needs a rerun, rerun all jobs.
2. Download it: `gh run download <run> -n candidate-packages -D <dir>`. The files are in `<dir>/<version>/`.
   The artifact is kept for 14 days.
3. Check `candidate.json` and `symbols.sha256`:
   - `libraryRevision` is the merge commit;
   - `libraryDirty` is `false`;
   - every `.nupkg` matches its SHA-256 in `packageSha256`;
   - every symbol package (`.snupkg`) matches its SHA-256 in `symbols.sha256`, which candidate creation writes:
     run `sha256sum -c symbols.sha256` from `<dir>/<version>/`.
   Stop on any mismatch.

## 3. Publish the prerelease

Publish only when a consumer needs the content. Write the notes first:

- start with `Changes since <previous prerelease>:`;
- one bullet per PR, with its number;
- **breaking** changes, behaviour changes and new dependencies (transitive ones included) in bold;
- end with `Prerelease only; nothing is published to a package registry.`

Then pack the one archive of the packages, from this repository at any revision that has the command. It verifies
every `.nupkg` against `packageSha256` again and writes `<dir>/<version>/candidate-packages.tar`. `stage-candidate`
downloads that one asset first and falls back to the single packages, so a release without it still works:

```bash
dotnet run --project tools/SharedKernel.CI.Tool -c Release -- pack-candidate-archive --candidate <dir>/<version>
```

Download the prebuilt tool files of the same run, `gh run download <run> -n candidate-tool-assets -D <dir>/<version>`,
and check that `libraryRevision` and `packageVersion` in `tool-assets.json` are the candidate's and that
`sha256sum tool-assets-linux-x64.tar` gives the hash under `archive`. The archive holds the native `ci` that a
consumer stages with, the native `inventory`, `repo`, and `secrets`, and the library `libe_sqlite3.so`.

Then, from `<dir>/<version>`, with the other files unchanged:

```bash
gh release create v<version> --prerelease --target <libraryRevision> --title "<version>" \
  --notes-file <notes.md> candidate.json symbols.sha256 candidate-packages.tar \
  tool-assets-linux-x64.tar tool-assets.json *.nupkg *.snupkg
```

## 4. Move a consumer to it

In the consuming repository, on its own branch, when the candidate it pins has `adopt-candidate`:

1. Preview with `ci adopt-candidate --version <version> --repository <owner/name> --forge github --output <feed>`, then repeat it
   with `--force`. It takes the pin from the release, stages the verified packages, moves the version in
   `Directory.Packages.props` and `.config/dotnet-tools.json`, and regenerates the lock files of the solution and of
   every publish profile. Never edit the pin by hand.
2. Fix what it reports on standard error: each file that still names the previous version, and a `global.json` that
   differs from the library's when the consumer builds the tool from source.
3. Move what the command does not know: the hash of the prebuilt tool archive below, and workflow references to
   `libraryRevision`.
4. Continue with "Build and run every test suite" below.

[The CI tool guide](../../../tools/SharedKernel.CI.Tool/README.md#adopt-candidate) gives the files the command expects.

A consumer whose pinned candidate lacks the command does its steps by hand:

1. Copy `candidate.json` unedited over `.config/sharedkernel-candidate.json`.
2. Move the version in `Directory.Packages.props` and `.config/dotnet-tools.json`.
3. On Linux x64, stage with the prebuilt `ci` of the release; the consumer's `global.json` is then independent of this
   repository's and no checkout is needed:

   - write the hash under `archive` in the release's `tool-assets.json` to the consumer's pin of the archive, such as
     `.config/sharedkernel-tool-assets.sha256`, as the line `<hash>  tool-assets-linux-x64.tar`;
   - download `tool-assets-linux-x64.tar` from the release;
   - run `sha256sum --check` on it against that pin before extracting it or running anything from it. This is the
     only check of the first download: `verify-tool-assets` is inside the archive;
   - extract it and run `ci stage-candidate --pin <pin> --output <feed> --repository <owner/name> --forge github`, without
     `--library-root`. It checks the pin, the release's `candidate.json` and every package SHA-256 again.

   [Command-line tool guidance](../../../docs/command-line-tools.md#staging-with-the-prebuilt-tool) has the commands.
4. On any other platform there are no prebuilt tool files: build `dotnet ci` from a checkout of `libraryRevision` and
   pass it as `--library-root`. `global.json` must then have the same `sdk.version` and `sdk.rollForward` as this
   repository at `libraryRevision`, and the checkout must be clean at that revision; `stage-candidate` checks both,
   with the pin and every SHA-256.
5. Regenerate every lock file: `dotnet restore <solution> --force-evaluate`, then
   `dotnet restore <project> -p:PublishProfile=<name> --force-evaluate` for each publish profile.
6. Build and run every test suite. Adapt to the breaking changes in the notes.
7. Commit the pin as `chore(sharedkernel): adopt candidate <version>`. Commit each code change it needs separately.
8. When the branch is published through the GitHub App and the pin also changes `.github/workflows/`, keep the workflow
   change in a commit of its own and leave it out of `publish`: the App may not push it. Once the branch is on the
   remote, the maintainer adds it from their own terminal, with their own credentials and signing key:
   `dotnet github-app add-commit --branch <branch> --commit <commit>` previews it, and the same command with `--force`
   pushes it. The [GitHub App tool README](../../../tools/SharedKernel.GitHubApp.Tool/README.md#add-commit) has the rules.

## 5. Record consumption evidence

1. In this repository, `gh workflow run ci.yml -f candidate_version=<version>` stages the published prerelease.
   It consumes it on Linux and Windows, including NativeAOT.
2. When the run succeeds, download its `published-candidate-*` artifacts.
3. In the consumer, run
   `dotnet release merge-evidence --candidate .config/sharedkernel-candidate.json --evidence <each consumption.json>`.
   Never edit the pin by hand.
4. Commit as `chore(sharedkernel): record Linux and Windows consumption of <version>`.

## 6. Prune old prereleases

Run the `Prune prereleases` workflow:

- first with `apply=false`, to preview;
- then with `apply=true`.

Set `keep`, and list in `protect` every version a consumer still pins. Never protect the newest prerelease: protected
versions do not count toward `keep`, so protecting it keeps an older one instead. Tags always stay, and a version is never
reused.
