# Secrets engine and tool

Date: 2026-11-09. Status: accepted.

Repositories that keep secrets in git encrypt them with [age](https://age-encryption.org) and [SOPS](https://getsops.io). Three
questions recur and are easy to get wrong: is this recipient a public key or a private identity, does this file open for exactly the
people the rule names, and did a secret ever reach an argument, an environment variable, or a log. `SharedKernel.Secrets` answers them as
types, a metadata reader, and the operations of a repository's secrets; `SharedKernel.Secrets.Age` and `SharedKernel.Secrets.Sops` run the
programs; and `dotnet secrets` is a thin command line over them, as the [tool engines ADR](20261115-tool-engines-and-thin-wrappers.md)
lays out. The [engine README](../../src/SharedKernel/SharedKernel.Secrets/README.md) describes the types, the runner and the reader; the
[tool README](../../tools/SharedKernel.Secrets.Tool/README.md) describes the commands and the
[threat model](../../tools/SharedKernel.Secrets.Tool/README.md#threat-model-and-limits).

## Decision

- **Run the programs; implement no cryptography.** The engine runs `age`, `age-keygen`, and `sops` and adds no NuGet package, direct or
  transitive, beyond SharedKernel libraries. The core holds what needs no program and defines the `IAgeTool` and `ISopsTool` seams; each
  program has its own provider library, so a consumer that only verifies references neither.
- **Read recipients without a third-party YAML library.** `sops.age[].recipient` is the only metadata the checks need. A line scan finds
  the one `sops:` block, the repository's reader in `SharedKernel.ConfigurationFiles.Yaml` parses it, and a SOPS layer accepts only the
  subset SOPS writes. The reader fails closed: anything else is an error, never an empty recipient list.
- **Judge files by name inside a rule's scope.** Every regular file inside the scope of a creation rule must be named `*.sops.*`, or
  `verify` exits 2 and lists it as not judged. There is no content sniffing and no ignore list in scope.
- **A pass says "labels consistent", never "verified".** A static check cannot bind an X25519 label to its stanza, so a label is proven
  only by trial decryption by its holder (`recipients check --prove-with-identity`, `--prove-absent-identity`) or by review against a
  trusted revision (`verify --base`).
- **Edit only in memory.** `edit` decrypts into a new owner-only directory on a tmpfs or ramfs, which is also the editor's `HOME`, and
  refuses to run elsewhere.
- **Replace files atomically and only when unchanged.** Updates, rotations and edits work on a private copy of the bytes that were read
  and checked, and replace the file only while it still holds those bytes: on Linux by exchanging names with `AtomicExchange` of SharedKernel.IO, elsewhere by a
  comparison just before a rename.
- **Changing recipients means changing the rule.** No command edits the configuration; `recipients update` re-wraps the data key for the
  changed rule and suggests `rotate`, because a removed holder may already know the data key.

## Rejected alternatives

- In-process cryptography or an age or SOPS library: it would add a dependency and its transitive packages to a security tool.
- A third-party YAML library for the metadata: the same dependency cost, and it parses far more than the checks trust.
- Detecting SOPS files by content inside a rule's scope. go-yaml reads spellings that a detector misses, such as a base64-encoded `sops`
  key with none of its letters in the file, so content inspection cannot be made airtight.
- `sops edit` on its own: it decrypts to a file under `TMPDIR`, which can be on a disk.

## Cost

- The supply chain of `age` and `sops` moves to the machine: pin and verify the programs where you install them.
- The repository owns the SOPS subset layer and the YAML reader under it; a change to that reader can change which encrypted files the
  engine accepts.
- A `.gitkeep`, a README, or any other non-secret file in a scoped directory must be renamed or moved out.
- `edit` needs a memory-backed file system, which Windows and macOS do not offer, and a tmpfs can still be written to swap.
- Where the platform cannot exchange names, a change made between the final comparison and the rename is lost.

## Deferred

- Extracting the vault manager's redaction and PEM helpers into a shared library. `SharedKernel.Encodings` holds the Bech32 code that
  this library and the vault manager share.
- Byte input and output in `SharedKernel.Processes`, once a second engine needs it, so `SystemToolRunner` can move there.
- An `edit` for systems without a memory-backed file system, such as Windows and macOS.
- dotenv, ini, and binary SOPS formats; SOPS key groups with thresholds beyond listing their holders.
- Plugin-specific behaviour (a plugin identity is a file path here; the programs do the rest).
