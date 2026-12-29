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
  [customize your local build](https://learn.microsoft.com/visualstudio/msbuild/customize-your-local-build)). An import can name
  files with a wildcard. The matches are imported in sorted order, and the documentation gives this as the way to offer an extension
  point without naming the files ([Import element](https://learn.microsoft.com/visualstudio/msbuild/import-element-msbuild#wildcards)).
  MSBuild's own `Microsoft.Common.props` imports the folders `ImportBefore` and `ImportAfter` this way
  ([source](https://github.com/dotnet/msbuild/blob/main/src/Tasks/Microsoft.Common.props)). The Arcade SDK takes the other way:
  the repository's part is in files with fixed names and one purpose each, such as `eng/Versions.props` and `eng/Build.props`
  ([Arcade SDK](https://github.com/dotnet/arcade/blob/main/Documentation/ArcadeSdk.md)).
- **A NuGet package.** A package's `build/<id>.props` and `build/<id>.targets` are imported without any file in the repository,
  but they must not set what affects restore, such as package references or the target framework
  ([MSBuild props and targets in a package](https://learn.microsoft.com/nuget/concepts/msbuild-props-and-targets)).
- **`testconfig.json`.** Microsoft.Testing.Platform reads one file and merges none. The command line wins over environment
  variables, which win over the file, and a project can set command-line defaults from MSBuild
  ([configuration](https://learn.microsoft.com/dotnet/core/testing/microsoft-testing-platform-config)). The documentation does not
  say whether the file may hold comments. Measured with version 2.5 on .NET 11: a test application ran its tests with a
  configuration file that had a `//` line before the object, a block comment, a trailing comma and an unknown top-level key, and it
  refused a file with an unclosed object.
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

Designs 1 and 4. Design 2 only for a file whose reader refuses comments, and built when the first such file is to be managed. No
managed regions.

- **A marker per file type.** The marker keeps its text and its hash. Its comment form follows the file's extension: `#` as today,
  an HTML comment for Markdown as today, an XML comment for `.props` and `.targets`, placed after the XML declaration when the
  file has one, as today's marker follows a shebang line, and a `//` line for a JSON file whose reader is known to accept comments.
  The baseline names those files one by one, `testconfig.json` first; an unknown `.json` file gets no marker.
- **A record for strict JSON, later.** A file whose reader refuses comments would get an entry of its path and the same hash in
  `.config/sharedkernel-repo.lock.json`, written by `repo baseline apply` in the same batch as the files and never edited by hand.
  No file that the baseline is to manage today needs it, so it is not built now.
- **Whole files, with an extension point where the format has one.** A managed file is still owned as a whole. For MSBuild the
  extension point is a folder:
    - The managed `Directory.Build.props` holds only the import of the file above it and a wildcard import of the `.props` files of
      one folder beside it. The managed `Directory.Build.targets` does the same for the `.targets` files.
    - Each shared concern is one managed file in that folder, owned as a whole with its marker, so a repository takes the profiles
      it wants and the entry files stay the same text for every repository.
    - A repository's own settings are further files in the same folder. The baseline never touches a file it did not write, and
      nothing in this repository names them.
    - A number at the start of each file name sets the order, with a documented range for a repository's own files. Each file has
      one documented purpose.
- **Not managed.** `.slnx` and `.csproj` files, because tools rewrite them, and a hash of the whole file would report every such
  rewrite as a hand edit.

### What `verify` reports

| State | A file with a marker (XML and `testconfig.json` included) | A strict JSON file, once the record exists |
| --- | --- | --- |
| Current | The body's hash equals the marker's and the configured content's | The file's hash equals the record's and the configured content's |
| Outdated | The body's hash equals the marker's, and the configured content differs | The file's hash equals the record's, and the configured content differs |
| Modified | The body's hash differs from the marker's | The file's hash differs from the record's |
| Unmanaged | The file has no marker | The file exists and the record has no entry for it |

`verify` also reports a record entry whose path is not configured any more, or whose file is gone, so that a deleted or renamed
file does not leave an entry behind.

### How a consumer adds settings of its own

- **`tests/Directory.Build.props`.** In a `.props` file of its own in the imported folder. A setting that has to win over a
  package's targets goes into a `.targets` file of its own there.
- **`tests/testconfig.json`.** Not in the file: the platform merges no second file. A consumer overrides a value through the
  platform's own order, with an argument in `TestingPlatformCommandLineArguments` of its MSBuild file or with an environment
  variable. A `TestingPlatformCommandLineOptionDefault` item does not work here: measured with version 2.5, the build then writes
  `<name>.testconfig.json` with only that default, and the coverage extension no longer read the shared file. A consumer that needs
  a different file as a whole names its own template as the `source` of the baseline entry, as today.

## Rejected alternatives

- **A record for every file instead of markers**: the file itself would no longer say that it is managed, so a reviewer sees an
  ordinary diff, and the record conflicts on every parallel `apply`. Tools that keep both treat the record as the weaker source.
- **A managed region inside a file**: none of the surveyed tools does it, each format needs a parser that understands its structure
  to place and find the region, and a split or doubled marker reads as "unmanaged" without a warning.
- **A `"//"` key as a marker in JSON**: it changes the content that a program reads, and a reader may validate its keys.
  Microsoft.Testing.Platform accepted an unknown top-level key when measured, but it fails validation on an unknown command-line
  option. A comment is not content.
- **Three states for JSON, as the write-once files have**: "outdated" and "modified" then look the same, so `verify` cannot say
  whether a difference is safe to overwrite.
- **One sibling file with a fixed name that the managed file imports when it exists**: it allows exactly one extra file, and the
  baseline's own settings could not be split by concern without listing each file in the entry file, whose text would then depend
  on the profiles a repository chose.
- **The shared settings in a NuGet package**: no file would need an owner, but the test settings include package references, which
  a package's files must not set.
- **Replaying local edits as a diff, as Copier and Cruft do**: it needs the old rendering of every template and a clean working
  tree, and it turns an update into a merge. The baseline's files are short and change rarely.

## Cost

- The baseline keeps a list of JSON files whose reader accepts comments, and each entry rests on a test, because a new version of
  a reader can change that. An editor or a strict JSON tool that opens `testconfig.json` reports the comment as an error.
- If the record for strict JSON is built later, a second mechanism exists beside the marker, with its own file, schema and
  stale-entry check, and it conflicts when two branches apply the baseline to such a file.
- The settings of a folder are spread over several files, and their order depends on the file names, which become part of the
  contract. A file with another extension or in another folder is not imported, and nothing fails; `repo baseline verify` has to
  report such a file. `repo verify-target-frameworks` follows only imports of the file above, so it does not read a property from
  the folder until its evaluator follows the wildcard import.
- A repository that already has a `Directory.Build.props` of its own moves its content into the folder when it takes a profile.
- A value of `testconfig.json` that the platform reads only from the file cannot be changed without replacing the file as a whole.

## Order of work

1. The comment form by extension, with the declaration-aware placement for XML. Files that carry today's marker need no change.
2. The entry files with the wildcard imports, the folder with its naming rule, the report of files the imports do not pick up,
   and the same imports in the evaluator of `verify-target-frameworks`.
3. The `//` marker for `testconfig.json`, with a test that runs a test application on a marked file.
4. The test-props profile: `tests/Directory.Build.props` after step 2, `tests/testconfig.json` after step 3.
5. `repo new` uses the same engine and gets the marker forms with it.
6. The record for strict JSON, when a file needs it.

## Not established

- Whether every extension that reads `testconfig.json` uses the platform's parser. A test runs a test application on a marked
  file with a section of xUnit and one of the coverage extension; other extensions are not checked.
- Whether Visual Studio or another editor moves or removes a comment before the root element of a `.props` file. `dotnet format`
  of SDK 11 does not: it left a marked `Directory.Build.props` with uneven indentation byte for byte as it was, while it
  formatted the C# file beside it.
- Whether readers of `global.json` other than the .NET host accept comments.
