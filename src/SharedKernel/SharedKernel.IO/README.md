# PandaBear.SharedKernel.IO

A dependency-free bounded seekable lease for multi-pass uploads and imports. Targets the repository's .NET version.

```csharp
using SharedKernel.IO;

await using var lease = await SeekableContent.Create(input, maxLength, memoryThreshold, ct);
await Validate(lease.Content, ct);
lease.Content.Position = 0;
await Store(lease.Content, ct);
```

Input remains caller-owned and open. A seekable input at position zero (such as `IFormFile.OpenReadStream()`) is
counted once with a pooled buffer, then returned uncopied as `Content`; the lease never disposes it, and its Position is
shared mutable state, so do not use the source concurrently or after the lease. Other input is copied from its current
position and the lease owns the copy. Dispose the lease after every consumer finishes. Use sequentially; rewind between passes.
Copied content above the configured memory threshold spills to a private temporary file deleted on disposal.
Actual received bytes enforce the maximum; excess throws InvalidDataException. Empty input is valid.
Cancellation and copy failures clean up partial copies and restore a passed-through
source to position zero. Negative limits and unreadable input fail validation.

The threshold bounds retained content, not all process allocations. Hosts own request admission,
private temporary storage, disk quotas, and crash cleanup. Do not log input or temporary file paths.
NativeAOT analyzers are enabled; packed NativeAOT and Windows execution are not yet proven for this package.

To hand bytes you already hold to a `Stream` API without copying, use .NET's `System.IO.ReadOnlyMemoryStream`, which
replaced this package's type of the same name in .NET 11.

## Opening existing Linux files

`LinuxRegularFile.OpenRead(path)` returns a caller-owned read-only handle for a regular file. It refuses final symbolic links, directories and special files. Reading through the handle continues to use the verified file if its name changes. Set `requireOwnerOnly: true` for one hard link, ownership by the process's effective user and no group or other permissions. Callers that restrict ancestor directories or the contents of a file enforce those policies separately.

`LinuxDirectory.IsOwnedByCurrentUser(path)` tells whether the process's effective user owns a directory. It changes nothing and refuses a final symbolic link; pass the path through `FilePaths.ResolveLinks` first when a link is acceptable.

`LinuxHeldDirectory.Open(path)` opens a directory from the root down, follows no symbolic link in any part of the path, and keeps the directory open. `PathOf(name)` returns a path of an entry that goes through the open descriptor (`/proc/self/fd`), so work below the directory stays in it when another process renames it or puts a link in its place, and `AnchorPath` is such a path of the directory itself. `OpenChild` and `OpenOrCreateChild` go one level down in the same way, `ReadStatus` supplies owner and mode for the caller's own policy, `IsAt(path)` tells whether a path still names the directory, and `Flush` makes renames in it durable. `TryLock` takes an exclusive advisory lock without waiting; it binds only programs that take the same lock.

```csharp
using var home = LinuxHeldDirectory.Open("/home/example");
using var settings = home.OpenOrCreateChild(".example", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
using var file = LinuxRegularFile.OpenRead(settings.PathOf("settings.json"), requireOwnerOnly: true);
```

## Status of a file and exchange of two paths

`UnixFileStatus.Read(handle)` returns the type, permission bits, owner, number of hard links, device, inode and change time of a file that is held open, so a check and the use that follows concern the same file. `UnixFileStatus.ReadPath(path)` reads the same of the entry at a path; it does not follow a symbolic link in the last component, and it throws `FileNotFoundException` when nothing is there. `IsOwnerOnly` and `IsOwnedByCurrentUser` answer the two questions that a private file needs. A check of who can change an entry uses `SharedMode`: it is `Mode` without the right of the group to write when the group holds only the running account, as on a distribution with a umask of 002, and no access list gives another account a right. The kernel sets `ChangeTime` for every change of the content or the metadata, so it also moves when a program sets the time of the last write back. Both work on Linux and macOS; on Windows, on other systems and on Linux with a C library that has no `statx` they throw `PlatformNotSupportedException`. No test runs the macOS calls.

`AtomicExchange.TryExchange(first, second)` swaps the names of two existing entries on one file system in one step, so that no reader sees either name missing. It follows neither path when it is a symbolic link. It returns `false` and changes nothing where the exchange does not exist: outside Linux, with a C library other than glibc 2.28 or later, and on a file system that does not support it. The caller then chooses a fallback. Another failure, such as a missing entry, is an `IOException`.

```csharp
using var handle = LinuxRegularFile.OpenRead(path);
var status = UnixFileStatus.Read(handle);
if (!status.IsOwnerOnly || status.LinkCount != 1)
{
    throw new InvalidOperationException("The file is not private.");
}
```

## Protected standard input

`ProtectedInput.Read` reads a document of at most 1 MiB from standard input, hands the bytes to the caller's parser and clears them afterwards, so a secret is never an argument, a variable or a file. The input must end within the given time. `OpenRedirected` opens the standard input of the process, or returns `null` for a terminal; a test gives `Read` its own stream instead.

```csharp
var hosts = await ProtectedInput.Read(ProtectedInput.OpenRedirected, TimeSpan.FromMinutes(2), ParseDocument, ct);
```

## Atomic streaming writes

`AtomicFile.CreateIfAbsent` publishes a new file and returns whether this call won publication.
`AtomicFile.Replace` publishes over any previous contents. Both take a callback that can stream and
verify content before publication. Create the destination directory before calling either method.
On Unix, create-if-absent publication requires a filesystem that supports hard links.
If an existing file inventory reserves a temporary name prefix, pass that prefix to the
`Replace` overload. Temporary names consist of the prefix, a 32-digit hexadecimal identifier,
and `.tmp`. `AtomicFile.Replace(path, bytes)` publishes content already in memory synchronously, for a caller that
cannot await, such as a synchronous save. On Unix, `AtomicFile.Replace(path, bytes, mode)` gives the file exactly `mode`,
whatever the umask and whatever a replaced file had, and flushes the content to disk first.
For text files containing secrets, use `SecureFile.WriteAllText` for owner-only Unix permissions.

## Creating a complete directory

`FileTree.CreateIfAbsent(target, populate, ct)` gives the callback a private working directory beside the destination. Populate and verify the whole tree in the callback. Its successful return publishes the directory through one exclusive rename. An occupied target returns `false` and keeps its existing content, including an empty directory created by another writer.

Use a caller-controlled parent on one filesystem. The first creation reserves a persistent `.directory-publication-<hash>.lease` file containing the generation identity. An overlapping writer receives an I/O error. If the writer terminates while staging, retrying the same absent target reclaims the interrupted generation before invoking the callback. Leave the lease in place so retries can identify their own work. Linux and macOS use native exclusive renames. Windows uses a directory move and inherits access control from the parent. Linux and macOS working directories start with mode `0700`.

## Claimed and private directories

`DirectoryClaim.Acquire(directory)` keeps an existing directory to one owner, such as a service that removes every file in its
working directory that it does not know. The claim is an exclusive lock (`FileShare.None`) on the empty marker file
`.directory-claim` in the directory, held until the claim is disposed. A second claim, in the same process or in another
one, throws an `IOException` that names the directory. The operating system releases the lock when the owning process ends,
also when it crashes or is killed. The marker file stays after disposal and after a crash and never blocks the next claim:
only the lock counts, and deleting the file would let two owners lock two files of the same name. A missing directory is a
`DirectoryNotFoundException`; create it first. The lock binds programs that claim the directory through this type; on Unix it
is advisory. `Acquire` also refuses a directory whose marker file can be opened twice, which is the case with
`DOTNET_SYSTEM_IO_DISABLEFILELOCKING` and on file systems without locks.

`PrivateDirectory.Create(path)` creates a directory with mode `0700` on Unix and returns it. Missing parents are created with
the mode that the umask leaves, so only the named directory is private. An existing directory is verified and never changed:
a symbolic link, a directory that grants the group or others anything or withholds a permission from its owner, and, on Linux
and macOS, a directory of another user are an `IOException` that names the path. On Windows the directory is created without a
mode and nothing is verified; the parent's ACL governs access.

```csharp
using SharedKernel.IO;

PrivateDirectory.Create(workDirectory);
using var claim = DirectoryClaim.Acquire(workDirectory);
```

## Removing and copying a directory tree

`DirectoryTree.Remove(path)` removes a directory with everything in it as managed code, without starting a program, and
returns the full paths of what is left; an empty list means that nothing is left. It makes every directory of the tree
readable, writable and searchable for its owner first (`File.SetUnixFileMode`) and clears the read-only attribute on Windows,
so trees that a tool left unwritable go away. A symbolic link or a junction is removed itself, at any depth and as the path
itself: its target is neither entered, changed nor removed. A path where nothing exists returns an empty list, and a file at
the path is removed. Nothing outside the tree changes, so a tree in a parent that forbids removal is returned. Entries are
inspected by path: do not use it on a tree that another account can change during the removal. An entry whose name is not
valid UTF-8 cannot be addressed by .NET and is returned with its directory.

`DirectoryTree.Copy(source, destination, ct)` copies a directory to a path where nothing exists; an existing destination,
even an empty directory, is an `IOException`. Missing parents of the destination are created. File and directory symbolic
links are copied as links with their targets as written, so no link is followed, except a link as the source itself. On Unix
every copied file and directory gets the permission bits of its original. A destination that is the source or lies in it,
once the links in both paths are resolved and compared without regard to case, is an `ArgumentException`. Owners, times,
extended attributes and hard links between files are not kept. A socket, a named pipe or a device fails the copy on Linux
and macOS. A failed or cancelled copy leaves what it copied so far; remove it with `DirectoryTree.Remove`.

```csharp
using SharedKernel.IO;

DirectoryTree.Copy(prepared, checkout, ct);
var left = DirectoryTree.Remove(checkout);
if (left.Count > 0)
{
    throw new IOException($"{left.Count} entries of {checkout} could not be removed.");
}
```

## Content-addressed files

`ContentAddressedFileStore` keeps files in one directory under the lowercase hexadecimal SHA-256 of their bytes plus an
extension, such as uploaded images and fonts that are served with immutable caching: a name always holds the same bytes.
`Store(content, extension, ct)` creates the directory, writes through `AtomicFile.CreateIfAbsent` and returns a
`StoredFile` with the name and whether this call created the file; a file already present under the name is kept, so
concurrent stores of the same content write it once. `ContentAddressedFileStore.NameOf(content, extension)` gives the name
without writing, to check a record before storing. The extension is empty or a dot and ASCII letters or digits.
`PathOf(name)` and `Delete(name)` take a plain file name of ASCII letters, digits, `.`, `-` and `_` that does not start
with a dot, and refuse anything else, so a stored name can never reach outside the directory. The caller records the
names and deletes a file that no record uses; when its record cannot be saved, delete the file only if `Created` is true.

```csharp
using SharedKernel.IO;

var store = new ContentAddressedFileStore(mediaFolder);
var stored = await store.Store(image.Bytes, image.FileExtension, ct);
var saved = await SaveRecord(stored.Name, ct);
if (!saved && stored.Created)
{
    store.Delete(stored.Name);
}
```

## Secret files and path identity

`SecureFile.WriteAllText` writes private text such as a decrypted export. `SecureFile.WriteAllBytes` preserves arbitrary bytes, including zero bytes and invalid UTF-8. Both stage the complete content in the destination directory before publication. On Unix they create the temporary file with owner-only permissions, including when replacing a previously readable file. On Windows the containing directory's ACL governs access.

`SecureFile.TryCreate(path, bytes, ct)` creates a private file that must not exist yet: it flushes the bytes to disk, publishes them, and returns `false` when a file, a directory or a symbolic link already has the name.

With overwriting disabled, concurrent writers leave the winner's file intact. Windows uses a move without replacement. Unix creates a hard link and therefore requires a filesystem that supports hard links. If cleanup of the temporary name still fails after a retry, the exception identifies the published destination and the temporary name to remove. [Linux link semantics](https://man7.org/linux/man-pages/man2/link.2.html)

`FilePaths.ResolveLinks` returns a path with every symbolic link in it resolved, component by component as the operating
system follows them, and `FilePaths.MayNameSameFile` tells whether two paths may reach the same file, ignoring case because a
case-sensitive system can mount a case-insensitive volume. Use it to refuse writing an output over one of the inputs.

```csharp
using SharedKernel.IO;

if (FilePaths.MayNameSameFile(outputPath, inputPath))
{
    throw new InvalidOperationException("The output would overwrite the input.");
}

SecureFile.WriteAllText(outputPath, report, overwrite: false);
```

## Repository paths

`RepositoryPath` is a path that a configuration file names relative to a repository root: `/` separators, no root,
no `\` or `:`, and no empty, `.`, or `..` segment. `IsValid` and `TryParse` check text; `Parse` throws
`InvalidOperationException` for invalid text, because configuration readers validate first. `ResolveUnder(root)`
combines the path with the root and refuses a symbolic link in the path or any of its parent directories, so a
checkout cannot point a configured path outside itself.

```csharp
if (!RepositoryPath.TryParse(configuredScript, out var script))
{
    return Invalid("$.script must be repository-relative.");
}

var fullPath = script.ResolveUnder(root);
```

## Bounded whole reads

`BoundedReader.ReadFile(path, maxBytes, ct)` and `BoundedReader.ReadToEnd(stream, maxBytes, ct)` read small inputs, such
as configuration files, reports, and API responses, whole into a `byte[]`, and return `null` as soon as the input holds
more than `maxBytes` bytes, also when a file grows while it is read. The caller words the size error. A seekable stream
whose remaining length is already over the limit is refused without reading. `ReadFile` lets other processes write,
rename, or delete the file during the read and lets `FileNotFoundException`, `DirectoryNotFoundException`, and other
I/O errors propagate. `BoundedReader.ReadContent(content, maxBytes, ct)` reads an `HttpContent`, such as a response body,
the same way: a declared `Content-Length` over the limit is refused without reading.

`BoundedReader.ReadAllText` and `ReadAllBytes` take the place of the `File` methods with these names. They read a path up to
`maxBytes`, with or without a `CancellationToken`, and throw an `IOException` for a larger file, so a caller that handles I/O
errors needs no new case. `BoundedReader.TextFileLimit` (16 MiB) fits files that people write, and
`BoundedReader.ReportFileLimit` (256 MiB) fits generated reports and logs. `ReadAllText(reader, maxCharacters, ct)` reads a
`TextReader`, such as the output of a process. It reads and discards text over the limit before it throws, so the process does
not block.

The optional `PandaBear.SharedKernel.IO.Analyzers` package flags unbounded buffering of request and upload
streams (`SKIO001`) and hand-rolled copy loops into a `MemoryStream` (`SKIO002`) and points to this API.

See [stream intake policy](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/docs/stream-intake.md)
for ownership, limits, memory-map decisions, benchmark evidence, and application adoption boundaries.

## Reviewed manifests and artifacts

`ArtifactManifest.Read` deserializes a bounded manifest using caller-supplied `JsonTypeInfo` and
returns the SHA-256 of the exact file bytes. Select strict JSON options and validate the parsed model
in the consumer. `VerifiedArtifact.Read` returns bounded bytes that matched an expected SHA-256.
`VerifiedArtifact.Verify` checks a digest without retaining the file contents. Keep the artifact bundle
in a caller-controlled directory. The consumer owns migration phases, release policy, SQL validation,
and execution.

## Pinned downloads and verified installation

These operations cover a consumer that installs pinned release assets as a raw executable, as one member of a compressed
archive, or as a complete directory. The consumer's manifest keeps the release URLs, the pins, the target paths and the
platform choice; nothing here knows a release host or a tool.

| Step | Operation | Reads the network |
| --- | --- | --- |
| Plan an executable | `InstalledExecutable.Matches(path, sha256, ct)` | No |
| Plan a directory | `FileTree.Matches(root, treeSha256, ct)` | No |
| Plan a directory that its tool writes files into | `FileTree.Matches(root, treeSha256, ignoredFiles, ct)` | No |
| Fetch | `PinnedDownload.Read(client, uri, algorithm, digest, maxBytes, ct)` | Yes |
| Take one archive member | `TarContent.CopyFile(tar, member, destination, maxBytes, ct)` | No |
| Read a tar or ZIP containing exactly one regular file | `TarContent.ReadSingleFile(tar, member, maxBytes, ct)` or `ZipContent.ReadSingleFile(zip, member, maxBytes, ct)` | No |
| Expand an archive | `TarContent.Extract(tar, directory, new TarExtraction(maxBytes, maxEntries), ct)` | No |
| Install an executable | `InstalledExecutable.Replace(path, content, sha256, mode, ct)` | No |
| Install a directory | `FileTree.Replace(staged, target)` | No |

```csharp
if (!await InstalledExecutable.Matches(path, asset.InstalledSha256, ct))
{
    var download = await PinnedDownload.Read(client, asset.Url, HashAlgorithmName.SHA256, Convert.FromHexString(asset.Sha256), maxBytes, ct);
    using var tar = new GZipStream(new MemoryStream(download, writable: false), CompressionMode.Decompress);
    using var executable = new MemoryStream();
    await TarContent.CopyFile(tar, asset.Member, executable, maxBytes, ct);
    await InstalledExecutable.Replace(path, executable.ToArray(), asset.InstalledSha256, mode, ct);
}
```

- **Plan offline.** `Matches` reads only local files. An executable matches when it is a regular file, not a link, that
  its owner may execute and whose SHA-256 equals the pin. A directory matches when `FileTree.Digest` equals the pin. A
  second plan after a successful apply is empty; changed bytes, a lost execute permission, an added, removed or changed
  entry and a link in place of the target are all reported.
- **Reject before installing.** `PinnedDownload.Read` returns bytes only when they are within `maxBytes` and match the
  digest of the given algorithm, and throws `InvalidDataException` otherwise. A response without a success status throws
  `HttpRequestException` with its `StatusCode`. `InstalledExecutable.Replace` checks the content against the pin again
  and writes nothing on a mismatch.
- **Bounded, confined expansion.** `TarContent` reads an uncompressed tar stream, so the caller picks the decompressor.
  `CopyFile` copies the one regular file with the exact member name and rejects a missing, repeated, linked or oversized
  member. For a strict installer, `ReadSingleFile` checks the entry count, exact file name, type and expanded byte limit
  before returning bytes. Both readers leave the input open. Pass an uncompressed stream for tar and a bounded ZIP
  archive for ZIP. Verify the archive pin before reading and the executable pin before installation. `Extract` needs an absent or empty directory, stops at `TarExtraction.MaxBytes` expanded bytes or `MaxEntries`
  entries, and requires plain path segments after any leading `./` components. Repeated paths, interior `.` components,
  `..`, empty segments, rooted paths and names containing `\` or `:` are rejected. `StripComponents` counts each leading
  `./` as one segment, as GNU tar does. `Root` matches the first named directory.
- **Links.** Hard links, devices and FIFOs are always rejected, and symbolic links are rejected unless
  `TarExtraction.SymbolicLinks` is set. An allowed link must be relative, stay inside the directory and not pass through
  another link, and no entry may be written below a link.
- **Executable mode.** An extracted file is `rwxr-xr-x` when its owner could execute it in the archive and `rw-r--r--`
  otherwise; ownership, other mode bits and times are not restored. `InstalledExecutable.Replace` sets the mode the
  caller passes, which must let the owner read and execute the file. Windows has no execute permission, so it is neither
  set nor checked there.
- **Interrupted replacement.** `InstalledExecutable.Replace` writes the content and the mode to a temporary file in the
  destination directory and renames it over the destination, so the previous file or the new one is there, never a part
  of one; a link at the destination is replaced, not followed. `FileTree.Replace` renames an existing target beside
  itself as `<target>.previous-<id>`, renames the staged tree into place, and puts the previous tree back when that
  fails. It returns the previous tree's path for the caller to delete or keep. A process that ends between the two
  renames leaves no target, which the next plan reports and the next apply repairs. Stage on the target's volume.

`FileTree.Digest` is the SHA-256, as uppercase hexadecimal, of one record per entry in ordinal path order: the
forward-slash path relative to the root, a zero byte, the state, a zero byte, in UTF-8. The state is `directory`,
`link <target>`, or `file <SHA-256>` or `executable <SHA-256>` with the uppercase content digest. Links are recorded and
never followed.

`FileTree.Digest(root, ignoredFiles, ct)` and `FileTree.Matches(root, treeSha256, ignoredFiles, ct)` leave out files that a tool
writes into its own installation directory, such as a log. `ignoredFiles` holds paths relative to the root with forward
slashes, compared exactly. A file at such a path adds no record; a link or a directory there is recorded as everywhere else.

`TarContent.Extract` leaves the entries written so far when it fails. Extract into a staging directory, verify it with
`FileTree.Matches`, then publish it with `FileTree.Replace`, and delete the staging directory on failure. The
[Dev Container CLI bootstrap](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.DevContainers/DevcontainerCliBootstrap.cs)
uses the download, member and extraction operations.

## Checkpointed delivery

Use `CheckpointedDelivery.Run` for one bounded batch from a source with an opaque cursor. Supply a private directory
for each independent source and receiver. The source callback receives the last acknowledged cursor and returns a
`DeliveryBatch`, or null when caught up. The receiver callback completes after it accepts the supplied bytes.

Preview reports the available byte count without creating state or contacting the receiver. Apply takes an exclusive
lease, writes the exact payload and its cursor lineage to `pending.batch`, then verifies the stored bytes before
delivery. A failed send leaves that batch available after source rotation. On success it atomically replaces the
single-line `cursor` and retires the batch. Restarting after acknowledgment but before that cursor replacement can
deliver the same bytes twice. Choose a receiver that tolerates at-least-once delivery. A damaged batch or a mismatched
predecessor stops delivery and preserves the evidence. The state directory can contain sensitive source data.

`TarBundle.Compare` reads a gzip-compressed tar stream once and compares its regular files with a caller-provided manifest. It accepts a SHA-256 hex digest or null for each canonical relative path. The result contains ordinally ordered per-file verdicts. A repeated regular member yields null because its contents are ambiguous. Malformed gzip or tar, unsafe entries, links and exceeded limits raise `InvalidDataException`. The byte limit applies independently to the compressed archive, the decompressed tar including its framing, and the sum of logical regular-file sizes, including sparse holes. The original stream stays open. No archive member is extracted.

POSIX global headers may describe ownership, timestamps and comments. Other global fields can change how a subsequent member is interpreted and make the readback unproven. GNU PAX 1.0 sparse files require .NET 11 or later to verify their logical contents. Earlier runtimes and other GNU PAX sparse encodings return `InvalidDataException`.
