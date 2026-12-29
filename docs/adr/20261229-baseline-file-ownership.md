# Ownership of baseline files that cannot carry the marker line

Date: 2026-12-29. Status: proposed.

`repo baseline` shows that it owns a file with one line inside it: `# Managed by sharedkernel-repo baseline (sha256 …)`, or the same
text in an HTML comment for Markdown. The hash is of the body the tool wrote, with line endings normalised to LF, so `verify` tells
four states apart: current, outdated (unedited, but the configuration changed), modified (edited by hand) and unmanaged (no marker).

Two limits follow from that one mechanism:

- **File types.** A `#` line is not valid XML (`Directory.Build.props`, `.targets`), and strict JSON has no comments
  (`testconfig.json`, `stryker-config.json`). The baseline cannot own such a file, so a consumer writes
  `tests/Directory.Build.props` and `tests/testconfig.json` by hand.
- **All or nothing.** A managed file is owned as a whole. A consumer that needs one more property has no documented way to add it
  and keep the file managed.

The choice is how ownership of such files is recorded, and how a consumer adds settings of its own.

## What other tools do

| Tool | Where ownership is recorded | How local settings are added |
| --- | --- | --- |
| [Projen](https://projen.io/docs/introduction/) | A marker in each file; in strict JSON a `"//"` key ([source](https://github.com/projen/projen/blob/main/src/json.ts)). A checked-in manifest `.projen/files.json` exists only to delete orphans, and the tool treats it as untrusted ([source](https://github.com/projen/projen/blob/main/src/cleanup.ts)) | In the generating code ([escape hatches](https://projen.io/docs/concepts/escape-hatches/)), never in the file |
| [Copier](https://copier.readthedocs.io/en/stable/updating/) | One answers file per project, `.copier-answers.yml`, which must not be edited by hand | Local edits are expected; an update replays them as a diff, with conflicts inline |
| [Cruft](https://cruft.github.io/cruft/) | `.cruft.json` with the template commit | As Copier; `cruft diff` shows the divergence, `skip` leaves paths alone |
| [Nx sync generators](https://nx.dev/concepts/sync-generators) | Nowhere: the generator runs dry, and any change it would make means "out of sync" | Not in the generated files |
| [.NET Arcade](https://github.com/dotnet/arcade/blob/main/eng/common/README.md) | By directory: everything under `eng/common` is overwritten by automation | Outside that directory |
| [Terraform](https://developer.hashicorp.com/terraform/language/state/purpose) | State outside the objects, because not every object can carry a tag | In the configuration |
| [chezmoi](https://www.chezmoi.io/reference/source-state-attributes/) | In the source file names (`create_`, `modify_`, `exact_`) | A `modify_` script receives the current file and writes the whole new one ([guide](https://www.chezmoi.io/user-guide/manage-different-types-of-file/)) |
| [repo-file-sync-action](https://github.com/BetaHuhn/repo-file-sync-action) | Nowhere: a differing file opens a pull request | `replace: false` or `exclude` |
| [CODEOWNERS and rulesets](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-rulesets/available-rules-for-rulesets) | A guard on who may change a path, not a record of its state | Not applicable |

Three things stand out:

- **A marker in the file is the common first choice**, and a record outside the files appears where a file cannot carry one.
- **None of these tools owns a region inside a file.** Where part of a file is the user's, the whole file is rewritten from the
  current content (chezmoi) or the user's changes are replayed as a diff (Copier, Cruft).
- **A record outside the files goes stale.** Projen distrusts its own manifest, and Copier forbids editing its answers file.

The formats in question already have a way to layer settings, so a second file can hold what a consumer adds:

- **MSBuild.** The search stops at the first `Directory.Build.props`. A file imports another one explicitly, also only when it
  exists, and `Directory.Build.targets` is imported late and can override
  ([customize by directory](https://learn.microsoft.com/visualstudio/msbuild/customize-by-directory),
  [customize your local build](https://learn.microsoft.com/visualstudio/msbuild/customize-your-local-build)).
- **`testconfig.json`.** Microsoft.Testing.Platform reads one file and merges none. The command line wins over environment
  variables, which win over the file, and a project can set command-line defaults from MSBuild
  ([configuration](https://learn.microsoft.com/dotnet/core/testing/microsoft-testing-platform-config)).
- **`global.json`.** Comments are [documented as supported](https://learn.microsoft.com/dotnet/core/tools/global-json) by the .NET
  host. Other readers of the file were not checked, so this record treats it as strict JSON.
- **`stryker-config.json`.** No include or extension is [documented](https://stryker-mutator.io/docs/stryker-net/configuration/).

## Designs compared

| | 1. Marker per file type | 2. Record outside the files | 3. Managed region in a file | 4. Whole file plus an extension point |
| --- | --- | --- | --- | --- |
| The four states | All four where a comment exists; none for strict JSON | All four; unmanaged means no entry | Four for the region; the rest is unchecked | As 1 or 2 |
| A hand edit in review | A diff under a line that says not to edit | A plain diff with no warning in the file; only `verify` objects | An edit inside the markers; a deleted marker reads as unmanaged | As 1, and real changes land in the consumer's own file |
| A consumer's own settings | Not possible | Not possible | Outside the region | In a second, tracked file |
| A merge conflict | On the hash line; applying again resolves it | On the record, whenever two branches apply; entries of deleted files stay | Markers can be split or doubled | As 1; the second file conflicts like any code |
| Line endings | Safe, the hash is of the LF form | Safe with the same normalisation; a byte order mark needs a rule | As 1, plus white space at the region's edges | As 1 |
| Migration from today's marker | A comment style per extension | A new file with a schema, written in the same batch; stale entries reported | A parser per format that understands its structure | 1, plus a change to the templates |

## Proposed decision

Designs 1 and 4, with design 2 only for files that cannot carry a comment. No managed regions.

- **A marker per file type.** The marker keeps its text and its hash. Its comment form follows the file's extension: `#` as today,
  an HTML comment for Markdown as today, and an XML comment for `.props` and `.targets`, placed after the XML declaration when the
  file has one, as today's marker follows a shebang line.
- **A record for strict JSON.** A file that cannot carry a comment gets an entry of its path and the same hash in
  `.config/sharedkernel-repo.lock.json`. `repo baseline apply` writes the record in the same batch as the files, and nobody edits
  it by hand. Only such files have entries, so the record stays small and the marker stays the rule.
- **Whole files, with an extension point where the format has one.** A managed file is still owned as a whole. The template of a
  managed MSBuild file ends with an import of a named sibling file that is used only when it exists. The consumer owns that file
  and tracks it. Its name carries neither `.user` nor `.local`, because those names mean "not in source control".
- **Not managed.** `.slnx` and `.csproj` files, because tools rewrite them, and a hash of the whole file would report every such
  rewrite as a hand edit.

### What `verify` reports

| State | A file with a marker (XML included) | A strict JSON file |
| --- | --- | --- |
| Current | The body's hash equals the marker's and the configured content's | The file's hash equals the record's and the configured content's |
| Outdated | The body's hash equals the marker's, and the configured content differs | The file's hash equals the record's, and the configured content differs |
| Modified | The body's hash differs from the marker's | The file's hash differs from the record's |
| Unmanaged | The file has no marker | The file exists and the record has no entry for it |

`verify` also reports a record entry whose path is not configured any more, or whose file is gone, so that a deleted or renamed
file does not leave an entry behind.

### How a consumer adds settings of its own

- **`tests/Directory.Build.props`.** In the imported sibling file. A setting that has to win over a package's targets goes into a
  `Directory.Build.targets` of the consumer, which the baseline does not own.
- **`tests/testconfig.json`.** Not in the file: the platform merges no second file. A consumer overrides a value through the
  platform's own order, with a command-line default set in its MSBuild file or with an environment variable. A consumer that needs
  a different file as a whole names its own template as the `source` of the baseline entry, as today.

## Rejected alternatives

- **A record for every file instead of markers**: the file itself would no longer say that it is managed, so a reviewer sees an
  ordinary diff, and the record conflicts on every parallel `apply`. Tools that keep both treat the record as the weaker source.
- **A managed region inside a file**: none of the surveyed tools does it, each format needs a parser that understands its structure
  to place and find the region, and a split or doubled marker reads as "unmanaged" without a warning.
- **A `"//"` key as a marker in JSON**: it changes the content that a program reads. Microsoft.Testing.Platform fails validation on
  an unknown command-line option, and what it does with an unknown top-level key was not established.
- **Three states for JSON, as the write-once files have**: "outdated" and "modified" then look the same, so `verify` cannot say
  whether a difference is safe to overwrite.
- **Replaying local edits as a diff, as Copier and Cruft do**: it needs the old rendering of every template and a clean working
  tree, and it turns an update into a merge. The baseline's files are short and change rarely.

## Cost

- A second mechanism exists beside the marker, with its own file, schema and stale-entry check. It must use the marker's
  normalisation of line endings and needs a rule for a byte order mark.
- The record conflicts when two branches apply the baseline to a JSON file. Applying again on the merged branch resolves it.
- A consumer has one more file per managed MSBuild file that it extends, and a reader of the managed file has to follow the import
  to see every setting. `repo verify-target-frameworks` follows only imports of the file above and skips conditional ones, so it
  does not read a property from the sibling file until its evaluator follows that import.
- A value of `testconfig.json` that the platform reads only from the file cannot be changed without replacing the file as a whole.

## Order of work

1. The comment form by extension, with the declaration-aware placement for XML. Files that carry today's marker need no change.
2. The import of the sibling file in the templates of managed MSBuild files, and the same import in the evaluator of
   `verify-target-frameworks`.
3. The record for strict JSON: schema, the write in the apply batch, the four states in `verify`, and the report of stale entries.
4. The test-props profile: `tests/Directory.Build.props` after step 2, `tests/testconfig.json` after step 3.
5. `repo new` uses the same engine and gets both mechanisms with it.

## Not established

- Whether the parser of Microsoft.Testing.Platform tolerates comments or unknown top-level keys in `testconfig.json`. Step 3 does
  not depend on it. A test that feeds such a file to a test application would settle it, and a tolerant parser would allow a marker
  in that one file later.
- Whether Visual Studio, `dotnet format` or another tool moves or removes a comment before the root element of a `.props` file. The
  first step needs a test that formats a managed file and verifies it afterwards.
- Whether readers of `global.json` other than the .NET host accept comments.
