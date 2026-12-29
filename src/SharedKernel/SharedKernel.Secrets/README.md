# PandaBear.SharedKernel.Secrets

An engine for secrets that live in git as [age](https://age-encryption.org) and [SOPS](https://getsops.io) files:
validated public recipients, references to identity files (never keys), creation rules, a SOPS metadata reader that fails
closed, repository verification, and `SecretsRepository`, which runs the operations of `dotnet secrets` over two seams,
`IAgeTool` and `ISopsTool`. The providers that run the local programs are separate packages:
[PandaBear.SharedKernel.Secrets.Age](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Secrets.Age/README.md)
and [PandaBear.SharedKernel.Secrets.Sops](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Secrets.Sops/README.md).
It has no NuGet dependency beyond other SharedKernel libraries, makes no network request, and implements no cryptography:
the programs do.

```csharp
using SharedKernel.Processes;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Age;
using SharedKernel.Secrets.Sops;

var runner = new SystemToolRunner();
var repository = new SecretsRepository("/repo", new SecretsPrograms
{
    Runner = runner,
    ExecutableResolver = PathExecutableResolver.Default,
    Age = () => ProcessAgeTool.Find(runner, PathExecutableResolver.Default),
    Sops = () => ProcessSopsTool.Find(runner, PathExecutableResolver.Default),
});

// 0 when every SOPS file matches its rule, 1 for a difference, 2 when the result cannot be known.
var exitCode = await repository.Verify(new VerifySettings { BaseRevision = "origin/main" }, Console.Out, Console.Error, ct);

// The value objects and the reader work on their own, without a program.
var rules = await SecretsConfigurationFile.Read("/repo", ct);
var path = EncryptedFilePath.Create("secrets/app.sops.yaml").Value;
var holders = (await SopsFileReader.ReadRecipients("/repo/secrets/app.sops.yaml", ct)).Value;
var check = RecipientVerification.Compare(holders, rules.FirstMatch(path)!);
```

## Value objects

Each is built only through a `Create` that returns a `Result`; its validation error says what is wrong and never repeats
the input.

- `AgeRecipient`: a public recipient. It accepts Bech32 recipients whose human-readable part is on an allow-list (`age`,
  `age1pq`, `age1tag`, `age1tagpq`, and the plugin parts `age1yubikey`, `age1tpm`, `age1se`, `age1fido2-hmac`) and SSH
  recipient lines `ssh-ed25519 <key>` and `ssh-rsa <key>` with no comment, no white space in the key, canonical base64, and a blob that
  parses exactly (an ed25519 key is 32 bytes, an RSA key two minimal positive integers, nothing after it). A native `age1...` recipient must carry a 32-byte
  key. A Bech32 recipient is stored lowercase, so the uppercase spelling is equal. Private identities
  (`AGE-SECRET-KEY-1...`, `AGE-PLUGIN-...`) are rejected with their own message.
- `AgeRecipientSet`: distinct recipients with order-insensitive equality: a reordered set is equal, a subset or a
  superset is not.
- `AgeIdentityRef`: the absolute path of an identity file. Text that looks like key material is refused with "Pass the path
  of an identity file, never the key itself." A plugin identity is referenced the same way, as the file that holds its stub.
  `AccessProblem` says why the file is missing or not private, without reading it.
- `EncryptedFilePath`: a safe relative path (`/` separators, no empty, `.` or `..` segment, no `\`, `:`, or control
  character) whose file name matches `*.sops.*`. `ResolveUnder(root)` joins it to a root and refuses a symbolic link.
- `SecretRef`: `secrets/app.sops.yaml#db.password` or `...#servers[0].token`. It names a value; it never holds one. Key
  names are limited to ASCII letters, digits, `_`, and `-`.
- `SopsCreationRule`: a path expression, an exact recipient set, and the least number of recipients. The minimum is the
  caller's parameter (a rule with fewer recipients cannot be built), not a constant of the library. The expression is
  unanchored like SOPS's `path_regex` and compiles with `RegexOptions.NonBacktracking` and a one-second timeout, so
  look-around and back-references are refused. `SopsCreationRuleSet.FirstMatch` returns the first matching rule, as SOPS does.

Bech32 is the BIP-173 variant (not Bech32m) with no length limit, which is what the [age specification](https://github.com/C2SP/C2SP/blob/main/age.md)
requires. It comes from [PandaBear.SharedKernel.Encodings](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Encodings/README.md),
whose tests check it against the BIP-173 vectors and reject the Bech32m vectors.

## Repository operations

`SecretsRepository` takes the root and the programs, and each operation takes a settings record, writes what it reports with
control characters escaped, writes a refusal or failure to the error writer, and returns a `ToolExitCodes`
value of SharedKernel.Processes: `Success` (0), `Failed` (1) when a check found a difference, or `NoResult` (2); `AgeIdentityFiles.Restore` adds one code. Plaintext travels only through the streams the settings open.

- `CreateIdentity`, `Encrypt`, and `Decrypt` with `OutputPath` preview without `Force`, and never overwrite a file.
- `ListRecipients` and `CheckRecipients` read metadata; `CheckRecipients` proves identities by a trial decryption.
- `Run` decrypts one value of a file with exactly its rule's recipients and starts a program that receives it in its environment, with an allow-list for all other variables. On Unix only you or root may be able to change the program, a link to it, or a directory above them; that check is by path and runs again directly before the start. It returns the exit code of the program, or a code of `RunExitCodes`.
- `UpdateRecipients` (keep the data key) and `Rotate` (a new data key) make a file's recipients exactly its rule's, and preview
  without `Force`. `Edit` lets a person edit the document through `sops edit` in a new owner-only directory under
  `EditSettings.TemporaryRoot`, which must be on a tmpfs or ramfs, and removes it afterwards. All three refuse a weakened
  file, check that the new version carries exactly the rule's recipients with nothing weakened, and replace the file only when
  it still holds the bytes it was read with: on Linux by swapping names with a flushed temporary file in one step and undoing
  the swap if another writer got there first, elsewhere by a comparison just before a rename. The directory is flushed to disk.
- `AgeIdentityFiles` is separate, because an identity lies outside every repository: `Check` reports whether an age identity file is a private regular file in a private directory, with no symbolic link in its path,
  which of the given recipients' identities it holds, and with `RequireSingle` whether it holds exactly one identity. `Restore` writes one native identity from a stream to a new private file,
  previews without `Force`, and returns `AgeIdentityFiles.AlreadyExists` (3) when the path is taken. The directories above
  the file are checked by path, at one moment: each must not be a symbolic link, and the last one must also be private and yours. Both need Linux or macOS; no test runs on macOS.
- `Verify` judges every file named `*.sops.*` against its rule, rejects every other file in a rule's scope, and with a base
  revision reports each label whose `enc` changed.
- `RegistryStatus` judges every credential that `.config/sharedkernel-secrets-registry.json` declares: whether its file stores the key,
  and whether the recorded date is within the maximum age on the UTC date of `RegistryStatusSettings.TimeProvider`. It reports a
  stored key that no entry declares, reads names and dates only, and decrypts nothing.
- `RegistrySet` stores a value from `RegistrySetSettings.OpenValue` under a declared key with `ISopsTool.SetValue` and records the UTC
  date of `RegistrySetSettings.TimeProvider` as the day the value changed. It refuses a key that the registry does not declare before it
  reads the value, and a value that the file already stores changes neither the file nor the date. The encrypted file is written before
  the registry file.

`SopsDocumentReplacement.Replace` keeps generated content in an encrypted file for exactly the recipients of its rule and returns `Unchanged`, `Pending`, or
`Replaced`. An owner-only receipt binds the content to the encrypted bytes, so an unchanged source needs no decryption and
no new version. An existing file with other recipients is refused, the rules are read again after the encryption, and a concurrent change of the file is never
overwritten. Settings can require a number of recipients, equal recipients in related files, and rules from another root. Content with a member name that ends in `_unencrypted`, at any depth, is refused, because sops would leave it in clear.
An error of the encryption names the exit code of sops and not its message, which can quote the content; `Encrypt` does the same.
**sops keeps every member name in clear**, so the names of the content are readable in the encrypted file.

A new file appears only when its content is on the disk, so a crash leaves all of it or none. On Linux the directories below the root are held open and are never reached through a symbolic link, the names are flushed too, and the
mode is 0600. macOS gets the same mode, but its directories are checked by path, one after another, so an exchange during the call is not noticed and the name can be lost in a crash. Windows checks by path too, and the file keeps the access rules of its directory.

A receipt is an HMAC-SHA-256 over digests of the content and of the encrypted bytes. Its key is 32 random bytes in `.receipt-key` of the state directory, created once. A receipt of another key counts
as no receipt, so without the key the next run encrypts once more. The state directory must lie outside the root of the files and the root of the rules. On Linux and macOS it must also belong to you and give nobody else a permission, and the key has mode 0600.
**On Windows neither the directory nor the key is checked**: both keep the access rules of the parent, so use a directory below your user profile. An apply removes temporary key files that a stopped run left more than a minute ago.
A receipt alone shows that a file was kept, and when it last changed. Whoever also holds the key can confirm a guess of the content, so keep neither in a repository or a shared backup.

`SecretsConfigurationFile` reads `.config/sharedkernel-secrets.json` with `SharedKernel.ConfigurationFiles.JsonConfigurationFile`.
The [tool README](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/tools/SharedKernel.Secrets.Tool/README.md) describes the
format and each command's exact behavior. `Read` does not check who can change the file. `ReadTrusted` refuses it unless the
file and every directory above it belong to the running account or root and neither group nor others can write to them, and no link is on the path.
On Windows only the running account, administrators, and the system may be able to change the file, its directory, and the root, and the
directories above the root are not checked. `VerifiedSopsDocument.ReadTrusted` has the same rule for an encrypted file, because recipients are
public and do not tell who wrote it. A sticky directory above the root, such as `/tmp`, is accepted when the running account owns the root. Resolve the links of the root first, for
example with `FilePaths.ResolveLinks`.

## Seams and the runner

`IAgeTool` (`GenerateIdentity`, `ReadRecipient`, `Encrypt`, `Decrypt`) and `ISopsTool` (`Encrypt`, `Decrypt`, `DecryptValue`, `UpdateKeys`,
`Rotate`, `SetValue`, `Edit`, `TrialDecrypt`, `ListRecipients`, `VerifyRecipients`) are what the providers implement over `IToolRunner`.
`UpdateKeys`, `Rotate`, `SetValue`, and `Edit` take the encrypted document the caller read, work on a private copy, and return the new
encrypted document; they never read or write the file. `EncryptedFileReplacement.Replace` is the matching write: it puts a new document in place of the
file only while the file still holds the bytes the caller read, and flushes it to disk. `ToolRuns.RunToSuccess` turns a run into a result whose error is one
line without the program's output, and `ToolRuns.CheckFileArgument` checks a path before it becomes an argument. `SystemToolRunner` is the real
runner:

- the program path is absolute and arguments go one by one, without a shell;
- plaintext, ciphertext, and documents go on standard input and come back on standard output, never in an argument. `SecretsRepository.Run` alone hands a
  secret value, decrypted or read from the stream of `RunSettings.OpenValue`, to a program, in the variables of its environment that the settings name; a `ToolRequest` that carries `AGE-SECRET-KEY-` or `AGE-PLUGIN-` text in an argument or environment value is refused;
- the child inherits **no** environment: it gets `LC_ALL=C` and the variables of the request, except a forge token (`GH_TOKEN`,
  `GITHUB_TOKEN`, `FORGEJO_TOKEN`, and the GitHub Enterprise tokens), which `ProcessEnvironment.RemoveForgeTokens` removes even when a
  request names it;
- standard output is limited to 16 MiB and standard error to 64 KiB (more ends the process), a run has a two-minute limit, and
  `ProcessTree` ends the whole process tree on a failure or cancellation;
- `RunAttached` runs a child on the caller's terminal with no time limit and without forcing `LC_ALL`, for the editor and for `Run`. With `ToolRequest.HasEndedInput`, which `Run` sets for a value from a stream, the child's standard input has already ended. A cancellation ends it at once, or, with `ToolRequest.EndsGracefully`, sends
  a termination signal and ends the process tree after `AttachedGracePeriod` (10 seconds). SIGHUP counts as such a cancellation, and SIGINT and SIGQUIT, which the terminal delivers to the child itself, only start the grace period. A child that detached itself from the tree keeps running, with the environment it got;
- nothing is logged. `ToolResult.Describe` is the failure line the providers use: the tool name, the exit code, and the first
  error line, cleaned of control characters and cut at 200 characters.

## Reading and checking recipients

`SopsMetadataReader.ReadDirectAge` requires each age recipient to have its own direct wrapping of the data key. It checks JSON and YAML for grouped or threshold-based wrapping and additional key providers. Compare its result with the expected creation rule to check the audience and content concerns.

`SopsMetadataReader` reads the key holders from a file's `sops` block without decrypting and without a third-party YAML
library. A line scan finds the one `sops:` block and keeps the data lines as text; the shared reader of
`SharedKernel.ConfigurationFiles.Yaml` parses the block, and a SOPS layer accepts only the subset that SOPS writes.
`RecipientVerification.Compare` then checks them against a rule:

- equal sets are `IsExact`; a missing recipient, an unexpected recipient, a non-age key holder (`kms`, `pgp`, `hc_vault`, and
  so on: whoever holds one can read the file), or any `Concerns` entry is not. Concerns are a non-default `unencrypted_*`,
  `encrypted_*`, or `mac_only_encrypted` setting (property names compared without regard to letter case, every YAML boolean spelling), an unknown
  property in the `sops` block, a comment outside it, and values that are not a complete `ENC[AES256_GCM,data:...,iv:...,tag:...,type:...]`
  (keys ending in `_unencrypted`, `null`, empty strings, and empty collections are allowed). Comments inside the `sops` block are refused;
- a recipient listed twice is an error, and each entry's `enc` must be an age file with exactly one recipient stanza of the type its
  label requires (X25519 for `age1...`, and for an SSH recipient the stanza type and key tag derived from the key). This proves the
  labels and the structure, not who can decrypt: the X25519 stanza holds an ephemeral share, never the recipient, so only a trial
  decryption by each holder (or a comparison with a trusted revision of the file: `SopsFileRecipients.Envelopes`) proves a label honest;
- **it fails closed.** A file the reader does not fully understand is an error, never an empty list that would pass for "no
  recipients": a YAML document marker or directive, a byte order mark, a tab indent, a top-level anchor, alias, tag, flow
  collection, or sequence, a top-level key that reads as `sops` without being spelled `sops:` exactly, a repeated key, a second
  `sops:` block, an invalid or duplicated recipient, or an `enc` that is not one recipient stanza. Inside the `sops` block a
  tab, an anchor, alias or tag, a non-empty flow collection, a folded or indented block scalar, a multi-line or escaped
  scalar, a value on the line after its key, and nesting deeper than 16 levels are errors too.
- Only YAML and JSON files are readable. dotenv, ini, and binary SOPS files are an error.

## Reading a document only when its recipients are right

`VerifiedSopsDocument.Read` takes one snapshot of an encrypted YAML or JSON file and checks on those bytes that the recipients are exactly
the ones the first matching creation rule requires. Pass the rules from a source that whoever changes the file cannot change, such as a reviewed checkout. `Decrypt` then decrypts the same bytes, so a file that is changed between the check
and the decryption has no effect.

```csharp
var file = EncryptedFilePath.Create("secrets/app.sops.json").Value;
var rules = await SecretsConfigurationFile.Read("/reviewed", ct);
var document = (await VerifiedSopsDocument.Read("/repo", file, rules, VerifiedSopsDocument.MaxBytes, ct)).Value;
using var plaintext = (await document.Decrypt(sops, identity, ct)).Value;
```

- With `rules`, a pass proves that the file's recipient labels are the ones your trusted rules require; the configuration under the root is not read.
- Without `rules`, the rule comes from `.config/sharedkernel-secrets.json` under the same root, and a pass proves only that this file and
  that rule agree. Someone who can change both can add a recipient to both, and the check passes.
- Neither overload proves who wrote the content: recipients are public, so anyone can encrypt a document to them.
- A file without a matching rule is refused.
- The document is opened through directories that are held open, without following a symbolic link at the root or below it. A link, a FIFO,
  a device, an empty file, a file over the limit, and text that is not UTF-8 are refused. Pass the root through `FilePaths.ResolveLinks`
  when a link to it is acceptable.
- The recipients are read with `SopsMetadataReader.ReadDirectAge` and compared with `RecipientVerification.Compare`; an error names the public
  recipients that differ. As with every check of labels, this does not prove who can decrypt.
- `Decrypt` gives the provider a copy of the ciphertext in a new owner-only temporary directory and removes it afterwards. The plaintext is
  never written to a file.
- A decrypted JSON document must be one object in which no object repeats a member name, also not in another case (`Token` and `token`):
  names are compared ordinally without regard to case, after their escapes are resolved. JSON that nests objects and arrays more than 64
  levels deep is refused with its own message. Refused plaintext is overwritten, and the error says why without quoting it.
- Decrypted YAML is not checked for repeated names, so `Decrypt` refuses a YAML document unless you pass
  `allowYamlWithUncheckedDuplicateNames: true`. Then read it with a parser that refuses repeated names.
- An error can hold the first line of the program's standard error, as with every provider call, and never its standard output.

## Reading an item of a password vault

`VaultConfiguration.ReadTrusted` reads `.config/sharedkernel-vault.json`, which names a program with the commands of rbw, and on Windows the
distribution of the Windows Subsystem for Linux that has it. `VaultClient.ReadItem` returns the note or the JSON text of the one item with an exact
name. A locked vault is a `VaultLockedException`, and the client never unlocks it:

```csharp
var configuration = await VaultConfiguration.ReadTrusted("/repo", ct);
var vault = new VaultClient(configuration, home, OperatingSystem.IsWindows(), async (start, token) =>
    await new BoundedProcessRunner(TimeSpan.FromMinutes(1)).Capture(start, default, 1024 * 1024, 64 * 1024, token));
using var note = await vault.ReadItem("example item", wholeItem: false, ct);
```

The caller runs the programs, so it sets the limits and must give them no standard input. The program is asked `unlocked` before each item, because its
other commands ask for the password of a locked vault.

## What .NET cannot guarantee

`SecretBytes` does not print itself (`ToString` is fixed text), lives in a pinned array that the garbage collector does not
move, and overwrites it on `Dispose`. The runner overwrites its working buffers as it grows them. Beyond that:

- an immutable `string` made from the bytes (`RevealUtf8`) cannot be cleared; neither can anything you pass to a stream or file;
- the child process's memory, the pipes, swap, and core dumps are outside this library;
- a reference you keep after `Dispose` sees zeros, but a copy you made earlier is yours.

Keep decrypted values short-lived, dispose them, and write them only where you mean to.

## Limits

- The sops provider is for Unix-like systems (`sops encrypt` reads `/dev/stdin`), and `Edit` needs a tmpfs or ramfs.
- Plugin recipients validate here, but the program you run must support them; `sops` support for plugin recipients is its own.
- Reading the key groups of a file with Shamir thresholds lists every holder; it does not judge the threshold.
- The atomic replacement uses `AtomicExchange` of SharedKernel.IO. This library calls `renameat2` (to move without replacing), `open`, `fsync`, and `close` from `libc.so.6` through
  source-generated `LibraryImport` declarations, loaded only from the system loader's directories (`DllImportSearchPath.System32`), so a
  planted copy next to the application is never loaded. Where the exchange is missing (glibc before 2.28, musl, macOS, Windows, or a file
  system that answers `EINVAL`), the file is compared just before a rename instead, and a directory that cannot be flushed is skipped.

### Moving encrypted files

`SecretsRepository.MoveFile` moves the original ciphertext to a free name in an existing directory of the same repository and filesystem. A SOPS document keeps its JSON or YAML format, exact recipient labels and minimum under both first-matching creation rules. Raw binary or armored `.age` files can move between paths outside every SOPS rule. A raw age header cannot identify its recipients. Moving a file never requires an identity or re-encrypts it.

The move validates the file captured under the temporary sibling name `<old-name>.moving`. If another file takes the destination, the original returns to its old name. After an interruption or an occupied original name, inspect the sibling and both paths. Preserve any newer file before returning the captured ciphertext to a free name and retrying. Linux, macOS and Windows require a filesystem supporting same-volume exclusive rename.
