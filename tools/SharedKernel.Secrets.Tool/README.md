# PandaBear.SharedKernel.Secrets.Tool

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Generates, checks, and restores [age](https://age-encryption.org) identities; encrypts, decrypts, and edits [SOPS](https://getsops.io) files; updates
their recipients and rotates their data keys; and checks that every encrypted file in a repository is encrypted to exactly the
recipients of its creation rule. It is a thin command line over `PandaBear.SharedKernel.Secrets` and its age and sops providers. **Secrets are never arguments**: plaintext travels on standard input and output only, except that `run` puts one value in the environment of a program that you name. The other
programs it runs get no environment except `LC_ALL=C` and, for `sops`, the path in `SOPS_AGE_KEY_FILE` (and for `edit`, the
editor and the terminal variables listed below). No program ever gets a forge token such as `GH_TOKEN`. Every `sops` call passes `--config /dev/null` and starts in an empty directory, so a `.sops.yaml` in the repository cannot change how data is encrypted.

## Prerequisites

`age`, `age-keygen`, and `sops` on `PATH` (only absolute `PATH` directories are searched, so a checkout cannot supply them). The
tool installs nothing and adds no dependency; verify and pin those programs where you install them. `verify`, `recipients list`,
and `recipients check` read the files' metadata and start no program.

## Installation

Install a validated candidate as a local tool from a trusted feed. Add the feed to `NuGet.Config`, map
`PandaBear.SharedKernel.*` to it, and map every other package, for example `*`, to the existing source.

```text
dotnet tool install PandaBear.SharedKernel.Secrets.Tool --version <validated-candidate-version>
```

A local tool runs as `dotnet tool run secrets -- verify`.

## Usage

Changes are previewed unless `--force` is given. `--root <path>` is the repository root and defaults to the current directory;
file arguments are relative to it. A relative root resolves from the current directory, an empty value is a command-line error, and a root that is not an existing directory fails with `--root is not an existing directory: <path>`.
An empty value is a command-line error for every option that takes a file or a directory.

```text
dotnet secrets browse --root .
dotnet secrets browse --root . --identity ~/.config/age/work.txt
dotnet secrets keygen --output ~/.config/age/work.txt
dotnet secrets keygen --output ~/.config/age/work.txt --force
dotnet secrets identity check --identity ~/.config/age/work.txt
dotnet secrets identity check --identity ~/.config/age/work.txt --recipient <age-public-key>
dotnet secrets identity check --identity ~/.config/age/work.txt --single
dotnet secrets identity restore --identity ~/.config/age/work.txt --recipient <age-public-key>
dotnet secrets identity restore --identity ~/.config/age/work.txt --recipient <age-public-key> --force
dotnet secrets encrypt secrets/app.sops.yaml
dotnet secrets encrypt secrets/app.sops.yaml --force
dotnet secrets decrypt secrets/app.sops.yaml --identity ~/.config/age/work.txt
dotnet secrets decrypt secrets/app.sops.yaml#db.password --identity ~/.config/age/work.txt
dotnet secrets decrypt secrets/app.sops.yaml --identity ~/.config/age/work.txt --output plain.yaml --force
dotnet secrets recipients list secrets/app.sops.yaml
dotnet secrets recipients check secrets/app.sops.yaml
dotnet secrets recipients check secrets/app.sops.yaml --prove-with-identity ~/.config/age/work.txt
dotnet secrets recipients check secrets/app.sops.yaml --prove-with-identity ~/.config/age/work.txt --prove-absent-identity ~/.config/age/revoked.txt
dotnet secrets recipients update secrets/app.sops.yaml
dotnet secrets recipients update secrets/app.sops.yaml --identity ~/.config/age/work.txt --force
dotnet secrets rotate secrets/app.sops.yaml
dotnet secrets rotate secrets/app.sops.yaml --identity ~/.config/age/work.txt --force
dotnet secrets edit secrets/app.sops.yaml --identity ~/.config/age/work.txt
dotnet secrets run --identity ~/.config/age/work.txt --secret secrets/app.sops.yaml#db.password --variable PGPASSWORD -- /usr/bin/psql --host db.example.invalid
dotnet secrets run --secret secrets/app.sops.yaml#api.key --variable API_KEY --variable CLIENT_API_KEY --pass HTTPS_PROXY -- /usr/local/bin/client
dotnet secrets run --rules-root /srv/reviewed --secret secrets/app.sops.yaml#api.key --variable API_KEY -- /usr/local/bin/client
<command that prints the value> | dotnet secrets run --value-stdin --variable API_KEY -- /usr/local/bin/client
dotnet secrets verify
dotnet secrets verify --base origin/main
dotnet secrets verify --base origin/main --allow-changed-recipients
dotnet secrets verify --allow-unverified-files
dotnet secrets --help
dotnet secrets registry status
dotnet secrets registry status --due-within 14
<command that prints the value> | dotnet secrets registry set api_token --identity ~/.config/age/work.txt
```

- `browse` lists SOPS and age documents. Select a file to see its creation rule and public recipient labels. Redirected output contains only metadata. Press Esc to close the browser.
    - F2 reviews the selected document using `--identity` or `SOPS_AGE_KEY_FILE`. The editor starts masked. Press F2 in the editor to reveal or hide UTF-8 text. Ctrl+S asks for confirmation with Cancel selected. Esc discards the draft. The SOPS editor uses a memory-backed workspace and preserves the existing data key and recipient labels. Standalone age headers hide the original audience, so saving asks you to enter and confirm every output recipient.
    - F3 moves the ciphertext to a free repository-relative name under an equivalent creation rule. The destination directory must already exist. See the [move and recovery details](../../src/SharedKernel/SharedKernel.Secrets/README.md#moving-encrypted-files).
    - F4 opens the existing creation-rule configuration. Review the ordered JSON rules before saving. The first matching rule applies. A successful policy edit changes how the tool evaluates files. Use `verify` to check the current ciphertext against the updated policy.
    - If a standalone age or policy save is interrupted, the original may be under `<name>.moving` beside a staging file. Preserve these files and any newer destination. Inspect them and recover the original under a free name before retrying.
- `keygen` runs `age-keygen`, which writes the identity file with mode 0600, and prints only the public recipient. It never
  overwrites a file. Back the file up; the tool cannot recover a lost key.
- `identity check` checks the identity file of `--identity` or `SOPS_AGE_KEY_FILE`: a regular file with one name (no second hard link) that
  belongs to you and gives nobody else a permission, in a directory that is private in the same way, with no symbolic link anywhere in
  the path. Without `--recipient` and `--single` it does not read the content and starts no program. Each `--recipient` (repeatable) asks whether
  the file holds the identity of that public key; the tool derives the public keys with `age-keygen -y`. The content of a file that is
  not private is not read. `--single` requires that the file holds exactly one identity (exit 1 for several and for none). The same identity
  twice is one, and with `--recipient` that identity must also be the one of the recipient. A file with a plugin or SSH identity cannot be
  judged by either option (exit 2).
- `identity restore` reads one age identity (up to 16 KiB of UTF-8 text, comments allowed) from standard input, never from an argument or a
  variable, and writes it unchanged to a new file with mode 0600, in one step. Pipe it from the program that keeps your backup, for example
  `<command that prints the identity> | dotnet secrets identity restore --identity ~/.config/age/work.txt --recipient <age-public-key> --force`.
  With `--recipient` an identity of another public key is not written (exit 1). Text that does not hold one distinct native identity is
  refused. An existing entry at the path, also a dangling link, is never overwritten (exit 3). A missing directory is created with mode
  0700; an existing directory that others can enter is refused and not changed. Without `--force` it reads nothing and writes nothing.
- `encrypt` finds the first creation rule that matches the new file, reads the plaintext from standard input (up to 16 MiB),
  encrypts it with `sops` to exactly that rule's recipients, creates the file, and reads it back to check the recipients. It never
  overwrites a file; without `--force` it reads nothing and writes nothing. For example
  `printf 'db:\n  password: ...\n' | dotnet secrets encrypt secrets/app.sops.yaml --force`, with the value coming from a
  file or a password manager rather than your shell history.
- `decrypt` writes the plaintext to standard output exactly as it is, unescaped, with no added newline. `file#key.path` decrypts
  one value (`servers[0].token` indexes a list). The identity is `--identity <path>` or the path in `SOPS_AGE_KEY_FILE`, never the
  key itself; a value that looks like a key is refused. `--output <path>` writes a new file instead and needs `--force`. The
  path is relative to the root (no `..`, no symbolic link), its directory must exist, and the file is created with a random name and
  mode 0600 next to its destination, exclusively, and renamed into place, so a failure leaves no partial plaintext. It never overwrites.
- `recipients list` prints the age recipients of a file, any other key holder (`kms`, `pgp`, ...), and concerns.
- `recipients check` compares a file's **labels** with its creation rule and prints `labels consistent` or the differences: a missing
  recipient, an unexpected recipient, a non-age key holder, or a **weakening**. A weakening is a non-default `unencrypted_regex`,
  `encrypted_regex`, `unencrypted_suffix`, `encrypted_suffix`, comment regex, or `mac_only_encrypted` setting (any YAML boolean
  spelling, any JSON letter case), an unknown property in the `sops` block, a comment outside it (comments are not covered by the
  checks), or a value that is not a complete `ENC[AES256_GCM,data:...,iv:...,tag:...,type:...]`. Keys that end with `_unencrypted`,
  `null`, empty strings, and empty lists and mappings are allowed, as sops leaves them in clear. Every run says once that
  it **proves labels and structure, not who can decrypt**.
- `recipients check --prove-with-identity <file>` adds the proof that labels cannot give: sops tries to decrypt the file with that
  identity file, in an empty directory with no configuration and with `HOME` pointing at that empty directory (so no key in the
  caller's `~/.ssh` or `~/.config/sops` can decrypt instead), and the plaintext is discarded unread. It reports `can decrypt` or
  `cannot decrypt` (exit 1). `--prove-absent-identity <file>` is the negative check for a revoked key: it must **not** decrypt
  (`CAN decrypt but must not` is exit 1). It only means something next to a `--prove-with-identity` that decrypts, so it is refused
  alone and skipped when no holder decrypted. Both can be repeated.
    - Every identity must first be a **readable regular file of age secret keys** (`AGE-SECRET-KEY-1...` lines and comments). A missing,
      empty, garbage, unreadable, or comment-only file, a directory, a FIFO or device (which would block; reads time out after five
      seconds), an SSH private key, or a plugin identity is exit 2 before any trial. SSH identities cannot be proven absent: an SSH key
      that is still a recipient would decrypt, so the tool refuses rather than guess.
    - Only two outcomes are verdicts about an identity: success, and sops saying the identity matches none of the file's recipients.
      Every other failure (a bad MAC, a parse error, a corrupted `enc`, a missing file, an unreadable identity, a timeout) is exit 2 and
      says `file could not be decrypted (not an identity verdict)`. A corrupted file therefore never reads as "this holder cannot decrypt".
- `recipients update` makes a file's recipients exactly its rule's while keeping the data key, as `sops updatekeys` does. **To
  change who can read a file, change its rule** in the configuration and run it: it previews the recipients it would add and
  remove, and with `--force` (and an identity that can decrypt) writes the new version. When it removes a recipient or another
  key holder it says to run `rotate`, because that holder may already know the data key.
- `rotate` encrypts every value again with a new data key for exactly the rule's recipients, as `sops rotate` does, so a removed
  recipient's copy of the old key reads nothing new. It previews unless `--force` is given. A file with a non-age key holder
  (`kms`, `pgp`, ...) is refused: run `recipients update` first, which removes it.
- `edit` opens the decrypted document in `VISUAL` or `EDITOR` through `sops edit`, which keeps the data key, so labels do not change.
  It needs a terminal and a file whose recipients already match its rule. The plaintext exists only in a new owner-only directory
  under `XDG_RUNTIME_DIR`, or `/dev/shm` when that is unset, which must be a **tmpfs or ramfs**: on a disk the command refuses. That
  directory is also the editor's `HOME` and `TMPDIR`, so its swap, backup, and history files stay there, and it is removed afterwards.
  The editor is an absolute path or a command in an absolute `PATH` directory, with arguments separated by spaces and no quotes, and it
  gets only `TERM`, `COLORTERM`, `LANG`, `LC_ALL`, `LC_CTYPE`, `LC_MESSAGES`, the absolute directories of `PATH`, `DISPLAY`,
  `WAYLAND_DISPLAY`, and `XDG_RUNTIME_DIR`. Use an editor that runs in the terminal: one that hands the file to an already running
  instance (`code --wait`, `emacsclient`) works outside that directory and may keep copies.
- `recipients update`, `rotate`, and `edit` refuse a weakened file, because sops keeps the weakening in every new version, and they
  write a new version only when it carries exactly the rule's recipients with nothing weakened. The new version is written next to the
  file, flushed to disk, and given the file's mode. On Linux it then swaps names with the file in one step and is kept only when the
  version it displaced is still the one that was read, so another writer's change is never overwritten; the directory is flushed
  afterwards, so the change survives a crash. Elsewhere the file is compared just before a rename. For `edit` a concurrent change
  means the edit is discarded; run it again.
- `run` takes one value, decrypted from a file (`--secret`) or read from standard input (`--value-stdin`), and starts the program after `--` with the terminal of the caller. **`--` is required**: without it nothing is read, decrypted or
  started, because `-h` or `--root` of the program would count as an option of the tool. An `@file` before `--` is read as a response file; after it, it is a word of the program.
    - The program is an absolute path without `.` or `..` to a regular file. On Linux and macOS the file, every link to it, and every directory above them must be changeable only by you or root; a sticky directory
      such as `/tmp` is accepted for your own entries. The check is by path, before the value is decrypted or read and again directly before the start, so your own account can still exchange the file between that check and the start. The interpreter of a script and the libraries of the
      program are not checked. Windows checks only that the file exists.
    - The value goes into every `--variable`; it never becomes an argument or a file. It is UTF-8 text of 1 byte to 64 KiB without null characters, and line ends inside it stay. Exactly one of `--secret` and `--value-stdin` is required.
    - With `--secret` the file is read once and must carry exactly the
      recipients of its creation rule before sops decrypts that copy. The rules come from `--rules-root`, or from the root of the file: **whoever can change that root can change the
      recipients together with the rules**, so name a reviewed checkout where that matters. An empty `--rules-root` is an error, and a relative one starts at the working directory.
    - With `--value-stdin` the value is everything on standard input to its end, without one line end (`\n` or `\r\n`) after it, because the clients of password vaults print one. Nothing else is trimmed. For example
      `<command that prints the value> | dotnet secrets run --value-stdin --variable API_KEY -- /usr/local/bin/client`. Standard input is read only after the names, the program, its arguments and the passed variables were accepted, and a terminal is
      refused. No encrypted file is read and no other program starts, so `--identity`, `--rules-root` and `--root` are command-line errors and `SOPS_AGE_KEY_FILE` does not matter. The program gets a standard input that has already
      ended, so it cannot ask questions there.
    - **A failed vault command can supply a wrong value.** `run` does not see the exit code of the command before the pipe. When that command fails after it printed a part of the value, or prints an error text on standard output, that text
      becomes the value and the program starts with it. Only a command that prints nothing is caught, as an empty value. The shell option `pipefail` reports the failure only after the program ran. To check the exit code first, use
      `v=$(vault-command) && printf '%s\n' "$v" | dotnet secrets run --value-stdin --variable NAME -- /abs/program`. In shells where `printf` is a builtin, such as bash, zsh and dash, it runs no program, so the value is in no argument that
      a process listing shows. The value then stays in the shell variable `v` until `unset v` or the end of the shell. `$(...)` removes every `\n` at the end of the output, not only one, and no `\r`; the `\n` that `printf` adds lets `run`
      remove one `\n` or `\r\n` as it does for a direct pipe. Under `set -x` the shell prints the assignment and the words of `printf`, value included, to standard error. Assign without `local` or `export` before `v`: with either of them
      the shell reports the status of that builtin, and the exit code of the vault command is lost.
    - Use `--secret` for a value that the repository keeps encrypted, and for a program that reads standard input. Use `--value-stdin` for a value that a password vault keeps, so no encrypted copy of it is needed.
    - The program gets no other variable than `HOME`, `USER`, `LOGNAME`, the absolute directories of `PATH`, `SHELL`,
      `LANG`, `LC_ALL`, `LC_CTYPE`, `TERM`, `COLORTERM`, `TMPDIR`, `XDG_CONFIG_HOME`, `XDG_DATA_HOME`, `XDG_CACHE_HOME`, `XDG_STATE_HOME`, `XDG_RUNTIME_DIR`,
      `DISPLAY`, `WAYLAND_DISPLAY`, `DBUS_SESSION_BUS_ADDRESS`, `SSL_CERT_FILE`, `SSL_CERT_DIR`, `DOTNET_ROOT`, and the ones that `--pass` names. A `PATH` without an absolute directory is left out.
    - `--variable` and `--pass` refuse these names in any letter case: `GH_TOKEN`, `GITHUB_TOKEN`, `FORGEJO_TOKEN`, `GH_ENTERPRISE_TOKEN`, `GITHUB_ENTERPRISE_TOKEN`,
      `GITEA_TOKEN`, `GITLAB_TOKEN`, `CI_JOB_TOKEN`, `ACTIONS_*`, `SOPS_*`, `LD_*`, `DYLD_*`, `GCONV_PATH`, `BASH_ENV`, `ENV`, `NODE_OPTIONS`, `NODE_PATH`, `PYTHONSTARTUP`, `PYTHONPATH`,
      `PERL5OPT`, `PERL5LIB`, `RUBYOPT`, `RUBYLIB`, `JAVA_TOOL_OPTIONS`, `CORECLR_*`, `DOTNET_PROFILER*`, `DOTNET_ENABLE_PROFILING`, `DOTNET_STARTUP_HOOKS`, `DOTNET_ADDITIONAL_DEPS`,
      `DOTNET_SHARED_STORE`, `DOTNET_GCNAME`, `DOTNET_GCPATH`, `DOTNET_DIAGNOSTICPORTS`, and `DOTNET_BUNDLE_EXTRACT_BASE_DIR`.
      The list guards against mistakes and is not a boundary: other variables can change what a program runs too, so pass only what the program needs. Age key material is refused as a value.
    - The exit code is the program's. After SIGTERM or SIGHUP the tool sends SIGTERM to the program. It leaves SIGINT (Ctrl+C) and SIGQUIT (Ctrl+\) to the terminal, which sends them to the program too. A program that still
      runs after 10 seconds is killed with its child processes. When the tool itself is killed with SIGKILL, the program keeps running.
    - Other processes of your account can read the environment of the program. A child process that detaches from the program is not killed and keeps the value.
- `verify` judges **only files named `*.sops.*`** (any letter case), and it rejects everything else in a rule's scope. This is a structural
  rule with no content inspection: inside the scope of any creation rule (the paths its expression matches), every regular file must be named
  `*.sops.<ext>`, or the run is exit 2 and lists the file as `not judged: name does not mark it as SOPS-encrypted (rename it to *.sops.<ext>, or
  move it out of the rule's scope)`. There is no content sniffing in scope and no ignore list, so nothing in scope is skipped because of what
  it contains (content tricks such as `!!binary c29wcw==:`, which go-yaml decodes to the key `sops`, cannot hide a file). A consequence is that
  `.gitkeep`, a README, or a non-secret file in a scoped directory fails the run: rename it, or move it out of the rule's scope. A file named
  `*.sops.*` is read (at most 16 MiB; a FIFO or device times out) and judged by the metadata reader, which fails closed (exit 2) on anything it
  does not fully understand: tags (`!`...) and `%` directives anywhere in YAML, complex keys, anchors, flow style, escaped keys, indentation, UTF-16,
  a second document, and more. It skips `.git`, the root `.sops.yaml` (the sops configuration), and nothing else by name: `bin`, `obj`, and
  `node_modules` are checked. A link, an unreadable directory, and a path with a control character, `:`, or `\` in scope are exit 2. It never passes on nothing: no
  covered file is exit 2. **Outside every rule the detection is best effort:** a file named `*.sops.*`, or a yaml, yml, json, env, or ini file that a
  heuristic recognises as SOPS, is listed as uncovered (exit 1, unless `--allow-unverified-files`, whose name says what you accept: nobody checks who can read those files). The heuristic
  cannot be complete, so keep SOPS files inside a rule's scope. A link where a rule applies, or whose children a rule could match, is exit 2; a link outside every rule that is named like a SOPS file is listed as uncovered.
- **The guarantee, precisely:** `verify` judges only files named `*.sops.*`; every other file in a rule's scope is rejected, so nothing in scope is skipped by content inspection. Content detection outside scope is best effort.
- `verify --base <rev>` is the strongest check that needs no key. For every judged file it reads the same file at that git revision
  (git by absolute path, arguments one by one, no shell, no user configuration; the revision cannot start with `-` or hold `:` or
  spaces) and compares each label's `enc` text. A label that is new, or whose `enc` differs, is `changed: needs review` (exit 1),
  because only someone holding the data key can legitimately produce a new `enc`, and a forged label has to. Paths are resolved from
  `--root` in both the working tree and the revision (`rev:./path`), so a root in a subdirectory of the repository compares each file with its own
  twin at that revision, never with a file of the same name at the top level; a file missing at the revision is new, and every label of it is changed. An unchanged label
  passes. `--allow-changed-recipients` accepts changes for a reviewed change, such as a deliberate rotation, which legitimately changes every `enc`.

- `registry status` judges every credential that `.config/sharedkernel-secrets-registry.json` declares and prints one line for each:
  `present`, `missing` (the file does not exist, or it has no such key), `overdue` (the recorded date is more than `maxAgeDays` ago),
  `due in <n> days` (only with `--due-within <days>`, for a credential that reaches its maximum age within that time), or a date that cannot
  be judged (a `maxAgeDays` without `lastChanged`, or a `lastChanged` in the future). Each top-level key that a declared file stores and no
  entry declares is `stored but not declared`. Any of these except `present` is exit 1, so a scheduled run with `--due-within` can warn
  before a credential expires. A declared file that is not a SOPS document, or cannot be read, is exit 2 and outranks the rest; so is a
  registry file that is missing, invalid, or declares nothing. The command reads the names that SOPS keeps in clear and the dates of the
  registry file. It decrypts nothing, needs no identity, starts no program, and compares dates with the current UTC date.
- `registry set <key>` stores the value from standard input under a key that the registry declares, with `sops set`, and records today's UTC
  date as `lastChanged` of the entry. The data key, the recipients and every other value of the file stay as they are, and a declared key that
  the file does not hold yet is added. The value is UTF-8 text of 1 byte to 64 KiB without null characters; one line end after it is not
  part of it. It reaches `sops` on standard input and is never an argument, a variable or part of the output. Needs sops 3.11.0 or newer.
    - A key that the registry does not declare is refused before the value is read. When more than one file declares the key, `--file <path>`
      names the one to write.
    - A terminal as standard input is refused: pipe the value in from the program that holds it.
    - To tell whether the value changed, the command decrypts the stored value of that key and compares it in memory. A value that the file
      already stores changes neither the file nor the date, so running the command twice is safe.
    - A key that holds a map or a list is refused, because one value would replace all of it; change such a key with `edit`.
    - The encrypted file is written first. When the registry file then cannot be written, was removed, or no longer declares the key, the
      command fails, says that the value is stored, and names the date to record by hand.
    - The registry file is read again before the date is written, so an entry that moved meanwhile still gets it. The file is written as
      indented JSON with the mode it had; its entries and their order stay.

Output escapes control characters in file names and tool messages. The plaintext of `decrypt` is data and is not escaped, so
pipe it, do not print it to a shared terminal or a log.

## Configuration

`.config/sharedkernel-secrets.json` is strict JSON with `"version": 1` (comments, trailing commas, and unknown or repeated
properties are errors):

```json
{
  "version": 1,
  "creationRules": [
    {
      "pathRegex": "^secrets/prod/",
      "recipients": ["age1...admin1", "age1...admin2", "age1...ci"],
      "minimumRecipients": 3
    },
    {
      "pathRegex": "^secrets/.*\\.sops\\.ya?ml$",
      "recipients": ["age1...admin1", "age1...admin2"],
      "minimumRecipients": 2
    }
  ]
}
```

- Rules are tried in order and the first match applies, as in SOPS. `pathRegex` is unanchored and compiled with the
  non-backtracking engine and a one-second timeout, so look-around and back-references are refused.
- `recipients` are public age recipients or `ssh-ed25519` / `ssh-rsa` lines without a comment. A private identity is rejected.
- `minimumRecipients` (1 to 64) is yours to set: a rule that lists fewer recipients is an error. The tool hard-codes no policy.
- Errors name the file and the JSON path and never repeat a value.

### Declared credentials

`.config/sharedkernel-secrets-registry.json` declares every credential that the repository is supposed to hold. It is strict JSON in the
same way, with `"version": 1`:

```json
{
  "version": 1,
  "credentials": [
    { "key": "forge_token", "file": "secrets/app.sops.yaml", "maxAgeDays": 90, "lastChanged": "2026-01-15" },
    { "key": "db", "file": "secrets/app.sops.yaml" }
  ]
}
```

- `key` is the top-level name of the value in `file`: 1 to 128 letters, digits, `_` or `-`. A key may be declared once per file.
- `file` is an encrypted YAML or JSON file named `*.sops.*`, relative to the root.
- `maxAgeDays` (optional, at least 1) is the most days a value may stay unchanged. Without it the credential never falls due.
- `lastChanged` (optional, `yyyy-MM-dd`) is the day the value last changed. The file records it, because neither SOPS nor most
  providers do.

## Exit codes

The codes mean the same in every tool (`ToolExitCodes` in SharedKernel.Processes).

| Code | Meaning |
| --- | --- |
| 0 | Success (for a check: labels consistent, and any requested proof or base comparison passed), or a preview that changed nothing. |
| 1 | A check ran and found a file whose recipients are not exactly its rule's recipients, a weakened file, a failed proof, an identity file that is missing, not private, or without the identity of a `--recipient`, one that does not hold exactly one identity for `--single`, an identity to restore that belongs to another recipient, (for `verify`) a file that no rule covers or a label that changed since `--base`, or (for `registry status`) a credential that is missing, overdue, due, or has an age that cannot be judged, or a stored key that is not declared; or a command-line parse error. |
| 2 | The result cannot be known or the request was refused: invalid or missing configuration, a `--root` that is not an existing directory, no matching rule, a missing program, a failed program, `--output` without `--force` or outside the root, an existing output file, `verify` with nothing to verify, a file, link, or directory that cannot be read, understood, or judged, an unusable `--base`, `--prove-absent-identity` without `--prove-with-identity`, a weakened file or a new version that is not exactly the rule's, a file that changed while it was rewritten, an identity file whose content cannot be judged, input of `identity restore` that is not one native identity, a directory that is not private for `identity restore`, `edit` without a terminal, an editor, a memory-backed temporary root, or a file that matches its rule, or `registry status` without a valid registry file that declares a credential. |
| 3 | `identity restore` only: something already exists at the path. It was not changed. |
| 125 | `run` only: the program was not started, for example because a name, the value, the file, the recipients, the identity or the program was refused, `--value-stdin` met a terminal, or the command was canceled. |
| 126 | `run` only: the program exists but cannot be started. |
| 127 | `run` only: there is no program at the path. |
| 137 | `run` only: the program was killed after a signal and the grace period of 10 seconds. |

Any other code of `run` is the program's, and a program can return these codes itself. A missing `--`, and a wrong choice of `--secret`, `--value-stdin` and the options that belong to them, are command-line errors (1).

## Limits

- `run --value-stdin` cannot tell a value from a partial value or an error text that a failed command wrote into the pipe. Check the exit code of that command first, as
  the description of `run` under [Usage](#usage) shows.
- .NET programs do not start on Linux when standard input is closed (`<&-`): the runtime prints `Failed to create CoreCLR` and exits 137 before the tool runs, so nothing is read or
  started. For `run` this 137 does not mean a killed program. Use `</dev/null` for an empty input.
- sops keeps the names of all members in clear, and this tool encrypts nothing else, so do not put a secret or a private fact into a name.
- Only YAML and JSON SOPS files have readable recipients. A reader that does not fully understand a file reports an error; it
  never treats the file as having no recipients. It refuses a YAML file with a second document, a byte order mark, a tab indent,
  a top-level anchor, alias, tag, or flow collection, or a top-level key that reads as `sops` without being spelled `sops:`.
- **Labels are not proof.** An X25519 recipient label cannot be bound to its stanza without a private key: encrypt to X, rewrite the
  label to A, and every static check still reports `labels consistent` while X decrypts. Only a trial decryption by each holder
  (`--prove-with-identity`, `--prove-absent-identity`) or a review of what changed since a trusted revision (`--base`) closes that gap.
  See [Threat model and limits](#threat-model-and-limits).
- A non-age key holder (`kms`, `pgp`, `hc_vault`) makes a file differ from its rule, because its holder can read the file. The
  tool does not remove them.
- .NET cannot guarantee that no copy of decrypted data remains in memory. `run` overwrites the bytes of the value before the program starts, but the
  text for the environment stays in this process until the garbage collector reuses its memory. The
  [library README](../../src/SharedKernel/SharedKernel.Secrets/README.md#what-net-cannot-guarantee) says what is and is not cleared.
- The commands that run `sops` are for Unix-like systems: `sops` reads plaintext from `/dev/stdin`, and `edit` needs a tmpfs or ramfs,
  which Windows and macOS do not offer. `verify`, `recipients list`, and `recipients check` without a proof run anywhere.
- `identity check` and `identity restore` need Linux or macOS, because they judge Unix owners and modes. `restore` needs a file system with
  hard links. Neither reads access control lists. No test runs them on macOS.
- Both check the directories above the identity file by path, at one moment. Each must not be a symbolic link; only the last one is also
  checked for its owner and mode. Whoever can rename one of the directories above it can swap it after the check.
- A tmpfs can be written to swap; `edit` cannot prevent that.

## Threat model and limits

The checks read file metadata. They are meant to catch a repository whose encrypted files are readable by more people, or by different
people, than the creation rule says, and a file that was never really encrypted. The attacker modelled can edit files in the repository
(a pull request) but is not a holder of an allowed key.

What the checks establish for a YAML or JSON file: there is exactly one `sops` block and the reader saw all of it; each listed recipient
is valid and listed once; each entry's `enc` is an age file with exactly one recipient stanza of the type the label requires, and for SSH
recipients with the tag derived from that key; no other key type (`kms`, `pgp`, `hc_vault`, ...) holds a key; no non-default
`unencrypted_*`, `encrypted_*`, or `mac_only_encrypted` setting is present; and every value is `ENC[...]`, `null`, an empty string or
collection, or under a key that ends in `_unencrypted`.

What they do not establish:

- **Who can decrypt.** sops never checks labels, and an X25519 stanza holds an ephemeral share and
  a wrapped key, never the recipient, so a label cannot be bound to a stanza by any static check. Encrypt to X, rewrite the label to the
  allowed A, and the file is structurally perfect while X decrypts. For that reason a pass is worded `labels consistent`, never
  "verified", and every run says it once. A label is proven honest only by **trial decryption** by its holder (`recipients check
  --prove-with-identity`, and `--prove-absent-identity` for a key that must be revoked) or by **review against a trusted revision**
  (`verify --base`): only someone who already holds the data key can produce a new valid `enc`, so a label whose `enc` is new or changed
  needs a human, and an unchanged one cannot have been forged since the base. The base check trusts the base revision; a rotation changes
  every `enc` and needs `--allow-changed-recipients` after review. A failed trial decryption is a verdict only when sops says the identity
  matches none of the recipients; every other failure is exit 2, because sops prints the same first line ("Failed to get the data key") for a
  wrong identity, a garbage or missing identity file, and a corrupted `enc`. So identities must first be readable regular files of age secret keys,
  SSH and plugin identities are refused (an SSH key that is still a recipient would decrypt), and the absent proof requires a decrypting holder
  in the same run. sops runs with `HOME` set to its empty working directory, because it otherwise tries `~/.ssh/id_*` and the caller's key file.
- **That the data key is wrapped for the label's key,** and that the MAC and the ciphertext are intact. Nothing here decrypts or verifies a MAC.
- **Plugin, hybrid, and tag recipients** beyond "exactly one stanza".
- **Keys named `*_unencrypted`,** which sops leaves in clear on purpose. Comments outside the `sops` block count as a concern, not a pass, because nothing checks them; comments inside it are refused.
- **Settings spelled in ways a consumer reads differently.** Property names are compared without regard to letter case, as Go's JSON decoder does, every YAML boolean spelling counts, and an unknown property in the `sops` block is a concern; another parser could still disagree on something not listed.
- **Nothing in scope is skipped by content.** Content inspection cannot be made airtight: go-yaml reads spellings that a text detector misses (a complex key, a tag, an anchor, a trailing tab, a backslash before U+2028, or `!!binary c29wcw==:`, a base64-encoded `sops` key with base64 `ENC[...]` values, none of whose letters appear in the file). So `verify` uses a structural rule: inside the scope of any creation rule every regular file must be named `*.sops.*`, or the run is exit 2 and lists it as not judged; there is no sniffing in scope and no ignore list. The price is that a `.gitkeep`, a README, or any non-secret file in a scoped directory must be renamed or moved out. Files named `*.sops.*` are judged by the metadata reader, which fails closed, and which refuses every YAML tag and `%` directive anywhere in the file because go-yaml decodes tagged scalars. The content heuristic that remains (token search after unescaping, normalisation, and separator removal) only serves outside every rule, where it lists files that look like SOPS as uncovered on a best-effort basis; it is incomplete by nature. Recommended: let rule scope directories hold only sops-named files, and have CI also run `recipients check --prove-with-identity` for a current holder and `--prove-absent-identity` for each retired key.
- **What `verify` reads.** Inside a rule's scope only files named `*.sops.*` are read (everything else is rejected by name); outside every rule only files named `*.sops.*` or with a yaml, yml, json, env, or ini extension are read, by a best-effort heuristic. A SOPS document with another name and extension outside every rule goes unnoticed. A directory whose children a rule could match is probed with sample child names, so an exotic expression could still hide a link.
- **A race on `decrypt --output`.** The destination is resolved without symbolic links and the file is renamed into place without overwriting, but a parent directory swapped for a link between the check and the rename is not detected. The temporary name is random and created exclusively, and it is removed on any failure, including cancellation.
- **A replacement without the exchange.** Where the platform or the file system cannot swap names, a change made between
  the final comparison and the rename is lost.
- **Editors that leave the private directory.** An editor that hands the file to an already running instance (`code --wait`,
  `emacsclient`) runs outside the private `HOME` and `TMPDIR`, and that instance may keep history, backups, or caches of the
  plaintext elsewhere. A tmpfs can be written to swap. Neither is detectable here.
- **dotenv, ini, and binary files,** which are an error, not a pass.
- **A compromised `age`, `age-keygen`, or `sops` program,** the machine's memory, swap, and core dumps.

### Refused inputs

Each of these is refused, or reported as not judged, rather than passed:

- A second YAML document, a byte order mark, or a `sops :` / `"sops":` spelling that hides the real block behind a fake one.
- A repeated label over two envelopes.
- A repository `.sops.yaml` with `unencrypted_regex: '.*'`.
- `verify` with no files, an unjudgeable path, or uncovered files.
- An SSH recipient with white space or trailing bytes in its key.
- A relabelled X25519 recipient, which only trial decryption or `--base` catches; it is not reported as verified.
- Directories named `bin`, `obj`, or `node_modules`, symbolic links, and files named `prod.yaml`, `prod.enc.yaml`, `prod.SOPS.yaml`, or
  `secrets/.sops.yaml`, none of which `verify` skips.
- `mac_only_encrypted: True` or a differently cased JSON name.
- Plaintext in a comment or after `#` on a value, and `ENC[hunter2]` posing as ciphertext.
- For `--prove-absent-identity`, a missing, empty, garbage, unreadable, directory, FIFO, or SSH identity, and a file that sops cannot read at
  all.
- Keys in the caller's home directory, which sops would otherwise fall back to.
- One-line JSON, indented or escaped YAML, UTF-16, and extensionless JSON binary stores in a rule's scope.
- Symbolic links outside a rule's own name, and a FIFO that would hang `verify`.
- `--base` with a root in a subdirectory, which would compare a file with a top-level twin.
- In-scope files whose `sops` key hides behind YAML syntax: `? sops`, `!!str sops:`, `&x sops:`, `sops:` plus a tab, flow YAML behind a comment
  or `---`, and an indented INI `[sops]`.
- A double-quoted scalar `"so\<U+2028>ps"`, which go-yaml reads as `sops`.
- `!!binary c29wcw==:`, `!<tag:yaml.org,2002:binary>`, and a `%TAG` handle spelled `!x!n%61ry`, whose base64 key and values contain neither
  `sops` nor `ENC[` in the file text.
