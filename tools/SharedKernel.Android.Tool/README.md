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
dotnet phone obtainium capture apply --secrets-root ../secrets --rules-root . --state ~/.local/state/phone --allow-absent
dotnet phone packages remove plan --list packages.list --state ~/.local/state/phone --serial fixture-serial --device-id fixture-hardware
dotnet phone packages disable apply --list packages.list --state ~/.local/state/phone --serial fixture-serial --device-id fixture-hardware --user 10
dotnet phone packages undo apply --list packages.list --state ~/.local/state/phone --serial fixture-serial --device-id fixture-hardware
dotnet phone releases check --window 30
dotnet phone releases check --network --details
dotnet phone inbox capture apply --name feeds --secrets-root ../secrets --state ~/.local/state/phone
dotnet phone qr apply --output codes
dotnet phone --help
```

`releases check` and `qr` read their JSON from standard input, so that a secrets tool can pipe it. `--export -` does the same for the export.

| Exit code | Meaning |
| --- | --- |
| 0 | Everything is current, was changed, or passed. Also `inbox capture` when no export has arrived. |
| 1 | A `plan` found a difference, or a release failed its check. Also a command line that does not parse. |
| 2 | The command was refused, failed, or was canceled, or it has no result: no phone is attached (0 with `--allow-absent`), or a release check proved nothing. |

## Configuration

`.config/sharedkernel-android.json` under `--root` (by default the current directory) is optional. It is strict JSON: `version` must be `1`, and an
unknown or repeated property is an error. Every section is optional. The values of `obtainium` up to `snapshotSchemaVersion`, and those of `releases`, are
the defaults.

```json
{
  "version": 1,
  "adb": {
    "endpoints": ["phone.example.invalid:5555"],
    "mdnsHost": "phone.example.invalid"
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
  rule. `--rules-root` takes the rules from a reviewed checkout instead. `exactRecipients` and `sameAudienceDocuments` make a wrong rule fail.
- `endpoints` and `mdnsHost` count only when no phone is attached, and only `capture apply` connects. Of the services that adb discovers, only the port is used, on
  the configured host. adb proves this machine to the phone, not the phone to this machine, so name only addresses that you trust.

## Obtainium

The declaration is JSON with the wanted apps. `obtainium` settings are optional:

```text
{ "version": 1, "apps": [{ "name": "Example", "source": "https://github.com/example/app", "obtainium": { "apkFilterRegEx": "arm64" } }] }
```

The tool manages `apkFilterRegEx`, `invertAPKFilter`, `filterReleaseTitlesByRegEx`, `includePrereleases`, `fallbackToOlderReleases`, `sortMethodChoice`,
`verifyLatestTag`, `versionDetection`, `trackOnly`, `allowIdChange` and `overrideSource`. A missing one gets its default, and every other setting of the phone stays.
An app that the phone does not know has no package name yet: it is left out of an import, and `--kind links` adds it first.

1. `render apply` writes a plain-text file. Review it. It must not lie inside `--secrets-root`.
2. `deliver apply` renders the inputs again, refuses a file that differs, and then copies the import file or opens the links. The phone checks the digest of
   a staged copy before it replaces the import file. Other apps with access to shared storage can read that file.
3. A person confirms each import on the phone. For links the tool waits until Obtainium shows the result. After a stop, a further run skips what the phone already shows.
4. `capture apply` stores the tracked apps without the settings of Obtainium, which can hold access tokens.

## Preinstalled packages

A list has one package per line. `remove` uninstalls for one user, and disables a package that Android protects. **Android can delete the data of a removed app, and an
undo restores the app, not its data**; `disable` keeps it. A package that the user installed is refused. Every command compares the hardware serial in the same shell on the phone.
The receipt in `--state` records the original state before each change, so an interrupted run can be repeated or undone. Keep it until the undo.

## Release check

The policy has `version` 1, `apps` as in the declaration, and `pins` by app name for every GitHub app:

```text
{ "tag": "^v\\d+$", "title": "^App ", "asset": "app-arm64\\.apk", "window": 30, "releases": [], "want": ["v2"], "reject": ["v3-beta"] }
```

`tag` and `title` are regular expressions, and `asset` must match a whole file name. `releases` is a recorded answer of the GitHub API, `want` the tags that it must select, and
`reject` the ones that it must not. `--network` applies the same pins to the published releases, and asks F-Droid for a build of each of its apps. A rate limit or an outage is reported as
not proven. No app is downloaded, and no digest or signature is checked.

## QR codes

```text
{ "version": 1, "codes": [{ "name": "installer", "url": "https://phone.example.invalid/app.apk" }] }
```

Each code becomes `qr-<name>.svg`. An address is https, without user information, and has at most 2048 ASCII characters.

## Output

Messages name positions, such as a line of a list, and never an app, an address or a serial. `releases check --details` names apps and tags, as JSON text without control characters.
