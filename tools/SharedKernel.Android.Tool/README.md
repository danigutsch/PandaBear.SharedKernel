# PandaBear.SharedKernel.Android.Tool

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Manages an Android phone through [adb](https://developer.android.com/tools/adb) and keeps the state of its apps in encrypted documents. `obtainium`
maintains the app list of [Obtainium](https://github.com/ImranR98/Obtainium), `packages` removes preinstalled packages with an undo, `inbox` stores
exports of other apps, `releases` checks pins, and `qr` draws addresses. Each `plan` only compares; only `apply` changes a file or the phone.

## Prerequisites

| Command | Needs |
| --- | --- |
| `obtainium deliver`, `obtainium capture`, `packages` | adb, and a phone that has authorized this machine |
| `obtainium capture`, `inbox capture` with a changed source | `sops`, and `.config/sharedkernel-secrets.json` with a creation rule for the document |
| `obtainium render` and `obtainium deliver` with `--secrets-root` | `sops` and an age identity file |
| `releases check --network` | access to `api.github.com` and `f-droid.org` |

Linux, or Linux under WSL with `adb.exe` of the Windows host, is the tested environment.

## Installation

Install a validated candidate as a local tool from a trusted feed. Add the feed to `NuGet.Config`, map `PandaBear.SharedKernel.*` to it, and map
every other package, for example `*`, to the existing source.

```text
dotnet tool install PandaBear.SharedKernel.Android.Tool --version <validated-candidate-version>
```

## Usage

```text
dotnet phone obtainium render plan --kind import --declaration apps.json --export export.json --output import.json
dotnet phone obtainium render apply --kind links --secrets-root ../secrets --identity ~/.config/age/work.txt --output links.json
dotnet phone obtainium deliver plan --kind import --declaration apps.json --export export.json --reviewed import.json --serial fixture-serial
dotnet phone obtainium deliver plan --kind links --offline --declaration apps.json --export export.json --reviewed links.json --serial fixture-serial
dotnet phone obtainium deliver apply --kind links --ack-timeout 300 --secrets-root ../secrets --identity ~/.config/age/work.txt --reviewed links.json --serial fixture-serial
dotnet phone obtainium capture plan --secrets-root ../secrets --state ~/.local/state/phone
dotnet phone obtainium capture apply --secrets-root ../secrets --rules-root ../reviewed --state ~/.local/state/phone --allow-absent
dotnet phone obtainium capture apply --secrets-root ../secrets --rules-root ../reviewed --state ~/.local/state/phone --device-id fixture-hardware --allow-empty
dotnet phone packages remove plan --list packages.list --state ~/.local/state/phone --serial fixture-serial --device-id fixture-hardware
dotnet phone packages disable apply --list packages.list --state ~/.local/state/phone --serial fixture-serial --device-id fixture-hardware --user 10 --force
dotnet phone packages undo apply --list packages.list --state ~/.local/state/phone --serial fixture-serial --device-id fixture-hardware
dotnet phone releases check --window 30
dotnet phone releases check --network --details
dotnet phone releases check --network --allow-unproven
dotnet phone inbox capture apply --name feeds --secrets-root ../secrets --rules-from-secrets-root --state ~/.local/state/phone
dotnet phone inbox capture apply --name feeds --secrets-root ../secrets --rules-root ../reviewed --state ~/.local/state/phone --delete-captured
dotnet phone qr apply --output codes
dotnet phone --help
```

`releases check` and `qr` read their JSON from standard input, so that a secrets tool can pipe it. `--export -` does the same for the export.

| Exit code | Meaning |
| --- | --- |
| 0 | Everything is current, was changed, or passed. Also `inbox capture` when no export has arrived. |
| 1 | A `plan` found a difference or did not compare encrypted inputs, a release failed its check, or a package change lacks `--force`. Also a canceled command, and a command line that does not parse. |
| 2 | The command was refused or failed, or it has no result: no phone is attached (0 with `--allow-absent`), or a release check left a source unproven (unless `--allow-unproven`), found an unsupported source that the policy does not acknowledge, or proved nothing. |

## Configuration

`.config/sharedkernel-android.json` under `--root` (by default the current directory) is optional. It is strict JSON: `version` must be `1`, and an
unknown or repeated property is an error. Every section is optional. The values of `obtainium` up to `snapshotSchemaVersion`, and those of `releases`, are
the defaults.

```json
{
  "version": 1,
  "adb": {
    "endpoints": ["phone.example.invalid:5555"],
    "mdnsHost": "phone.example.invalid",
    "hardwareSerial": "fixture-hardware"
  },
  "packages": {
    "protected": ["com.example.dialer"]
  },
  "obtainium": {
    "package": "dev.imranr.obtainium",
    "mirrorDirectory": "/sdcard/Android/data/dev.imranr.obtainium/files/app_data",
    "importFile": "/sdcard/Download/obtainium-import.json",
    "linkLimit": 30000,
    "snapshotSchemaVersion": 2,
    "declarationDocument": "phone/apps.sops.json",
    "exportDocument": "phone/obtainium-export.sops.json",
    "exactRecipients": 2,
    "sameAudienceDocuments": ["phone/apps.sops.json"]
  },
  "releases": {
    "window": 20,
    "captureWindow": 20
  },
  "captures": [
    {
      "name": "feeds",
      "directory": ".local/share/phone-sync",
      "pattern": "feeds-*.json",
      "omitMembers": ["accounts"],
      "document": "phone/feeds.sops.json",
      "exactRecipients": 2,
      "sameAudienceDocuments": ["phone/obtainium-export.sops.json"]
    }
  ]
}
```

- Documents are encrypted SOPS files relative to `--secrets-root`. A document is read or replaced only when it carries exactly the recipients of its creation
  rule. `exactRecipients` and `sameAudienceDocuments` make a wrong rule fail.
- `capture apply` encrypts new content, so it needs `--rules-root` with a reviewed checkout, or `--rules-from-secrets-root`. With the latter, **whoever can change the repository
  of the documents can add a recipient, and the next capture is encrypted to it.** The commands that only compare or decrypt use the rules of `--secrets-root` by default.
- **sops keeps every member name in clear.** The names in a captured export, such as the keys of a map, therefore reach the repository unencrypted. Leave out with `omitMembers` what must not be seen.
- Every option that takes a file or a directory refuses an empty value, and a relative path starts at the working directory.
- `--state` must lie outside both roots and be private. Linux and macOS check that it belongs to you with mode 0700; on Windows use a directory below your user profile. The [library README](../../src/SharedKernel/SharedKernel.Secrets/README.md#repository-operations) says what its receipts reveal.
- `endpoints` and `mdnsHost` count only when no phone is attached, and only `capture apply` connects. Of the services that adb discovers, only the port is used, on
  the configured host.
- A phone on the network needs `hardwareSerial` or `--device-id`; without one a plan and an apply end with 2 before it connects to the phone or runs a command on it. **The check tells phones apart and is not authentication**: adb proves this machine to the
  phone, not the phone to this machine, and the expected serial is sent to whatever answers, which can simply repeat it. Name only addresses that you trust.
- `hardwareSerial` is what the phone reports with `getprop ro.serialno`; `--device-id` replaces it. Every script of a capture or a delivery then checks it first, in the same shell, and another
  phone is neither read nor changed. A placeholder that many phones report, such as `unknown` or `0123456789ABCDEF`, is refused. One phone on USB and on the network is used through USB.
  Without an expected serial a phone on USB is used, and nothing runs on a phone on the network that is attached too.

## Obtainium

The declaration is JSON with the wanted apps. `obtainium` settings are optional:

```text
{ "version": 1, "apps": [{ "name": "Example", "source": "https://github.com/example/app", "obtainium": { "apkFilterRegEx": "arm64" } }] }
```

The tool manages `apkFilterRegEx`, `invertAPKFilter`, `filterReleaseTitlesByRegEx`, `includePrereleases`, `fallbackToOlderReleases`, `sortMethodChoice`,
`verifyLatestTag`, `versionDetection`, `trackOnly`, `allowIdChange`, `overrideSource`, `includeDrafts`, `invertReleaseTitlesFilter`,
`filterReleaseNotesByRegEx`, `invertReleaseNotesFilter`, `useLatestAssetDateAsReleaseDate` and `GHReqPrefix`. A missing one gets its default, and every other setting of the phone stays.
An app that the phone does not know has no package name yet: it is left out of an import, and `--kind links` adds it first.

1. `render apply` writes a plain-text file. Review it. It must not lie inside `--secrets-root`.
2. `deliver apply` renders the inputs again, refuses a file that differs, and then copies the import file or opens the links. The phone checks the digest of
   a staged copy before it replaces the import file. Another app with access to all files can read that file, and can also replace it between this check and the import, so
   import it at once.
3. A person confirms each import on the phone. For links the tool waits until Obtainium shows the result. After a stop, a further run skips what the phone already shows.
4. `capture apply` stores the tracked apps without the settings of Obtainium, which can hold access tokens. When Obtainium tracks no app, as after a new installation, an existing
   document stays unless you pass `--allow-empty`.

Decrypted documents, renderings and captures are overwritten with zeros after use as a best effort. Not overwritten are the text and JSON objects that are made from them, what a plain-text input or a pipe left in the memory of
the system, and what sops, adb and the runtime copied. Swap and hibernation can write all of it to the disk.

A `plan` decrypts nothing. With `--secrets-root`, `render plan` and `deliver plan` report `Not compared` and exit with 1; with plain files they compare.

## Preinstalled packages

A list has one package per line. `remove apply` and `disable apply` need `--force`; without it they report what they would do and exit with 1. `remove` uninstalls for one user, and disables a package that Android protects. **Android can delete the data of a removed app, and an
undo restores the app, not its data**; `disable` keeps it. A package that the user installed is refused. Every command compares the hardware serial in the same shell on the phone.
The receipt in `--state` records the original state before each change, so an interrupted run can be repeated or undone. Keep it until the undo. Its content is flushed to the disk before the phone changes; on Linux its name is too, while on macOS and
Windows a crash of the machine at that moment can bring the previous receipt back.

A list that names a protected package for `remove` or `disable` is refused by its line before anything changes. `packages.protected` of the configuration adds names to the built-in ones: `android`,
`com.android.packageinstaller`, `com.android.permissioncontroller`, `com.android.phone`, `com.android.providers.media`, `com.android.providers.media.module`, `com.android.providers.settings`,
`com.android.providers.telephony`, `com.android.settings`, `com.android.shell`, `com.android.systemui`, `com.google.android.packageinstaller`, and `com.google.android.permissioncontroller`.

## Inbox

`inbox capture` encrypts the newest file that matches a capture of the configuration. A file whose write time lies in the future is refused, because it would hide every later export, and so is
a file whose name is not portable. **The captured file stays in the directory as plain text.** `apply --delete-captured` deletes it once the document holds its content, unless it changed meanwhile;
older exports stay in any case.

## Release check

The policy has `version` 1, `apps` as in the declaration, and `pins` by app name for every GitHub app:

```text
{ "tag": "^v\\d+$", "title": "^App ", "asset": "app-arm64\\.apk", "window": 30, "releases": [], "want": ["v2"], "reject": ["v3-beta"] }
```

`tag` and `title` are regular expressions, and `asset` must match a whole file name. `releases` is a recorded answer of the GitHub API, `want` the tags that it must select, and
`reject` the ones that it must not. `--network` applies the same pins to the published releases, and asks F-Droid for a build of each of its apps. A rate limit or an outage is reported as
not proven and gives exit code 2, also when another source failed. `--allow-unproven`, which needs `--network`, accepts it when at least one other source passed. The report counts both. No app is downloaded, and no digest or signature is checked.

Without `--network` an F-Droid app is not judged, because it has no recorded list. The report counts such apps and names them by their position, with `--details` also by name. They do not change the exit code when a recorded list passes; a policy that
proves nothing gives 2.

A source that is neither GitHub nor F-Droid is unsupported, and so is an app whose `overrideSource` differs from the type of its address, `GitHub` or `FDroid`: Obtainium then reads the address as another
source type. Nothing is known about its releases, so the exit code is 2. The same holds for a GitHub app that declares another value than
the default for one of the last six settings of the list above, because the check does not apply them. Name the app in the policy to accept that. An entry that names a supported or unknown app is an error:

```text
{ "version": 1, "acknowledgedUnsupported": ["Example"], "apps": [{ "name": "Example", "source": "https://example.invalid/app" }], "pins": {} }
```

The address of an F-Droid app is `https://f-droid.org/packages/<package>`, with an optional language before `packages`.

**The check knows the declaration and not the phone.** Settings of the Obtainium app itself are neither seen nor reset. One is `GHReqPrefix`, the prefix for GitHub requests: with it Obtainium asks another host for
the releases, which can answer with other files. The tool resets only a prefix that is stored with one app. Settings of an app that the tool does not manage, such as a minimum age of updates, stay unseen too.

An expression has at most 4096 characters and is matched without backtracking. A pin with a lookaround, a backreference or an atomic group is refused with its JSON path. An app whose own filter (`apkFilterRegEx` or `filterReleaseTitlesByRegEx`)
needs one counts as unsupported, and the report names the path. The check matches with .NET, and Obtainium with Dart, where two things differ: `\d` matches every Unicode digit in .NET and only `0` to `9` in Dart, and `$` also matches before
a final line feed in .NET. Write `[0-9]` where that matters. A check reads at most 100 releases of
an app and 256 APK files of a release; a release with more fails.

## QR codes

```text
{ "version": 1, "codes": [{ "name": "installer", "url": "https://phone.example.invalid/app.apk" }] }
```

Each code becomes `qr-<name>.svg`. An address is https, without user information, and has at most 2048 ASCII characters.

## Output

Messages name positions, such as a line of a list, and never an app, an address or a serial. `releases check --details` names apps and tags, as JSON text without control characters, cut after 200 characters.
