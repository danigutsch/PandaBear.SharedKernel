# SharedKernel.ObjectStorage

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Host-neutral object-storage contracts.

`IObjectStore` writes, reads, lists, deletes, and signs direct uploads for application-owned, relative,
slash-delimited object keys. It carries no application key policy, variants, or publishing rules.

Provider implementations belong in separate packages. Use `SharedKernel.ObjectStorage.S3` for S3-compatible
storage or `SharedKernel.ObjectStorage.FileSystem` for an application-owned local directory.

## Writing content

`Put` keeps the same promises in every store. It reads seekable content from its start, stores the object only when the content
has the declared length and matches the optional checksum, and leaves the stream open for the caller to dispose. The checksum is
`sha256:` followed by 64 hexadecimal digits; any other form is an `ArgumentException`. Content that differs from its length or
checksum is an `InvalidDataException`.

A store implementation gets these checks from `VerifiedObjectContent`: `Validate` checks what the request declares, and `CopyTo`
copies the content while it checks it. Publish the destination only after `CopyTo` completes.

## Validated object identities

Use `ObjectStorageKey.From` or `TryFrom` to validate relative slash-delimited identities before passing
values between components. Keys reject rooted paths, empty and dot segments, backslashes, control
characters, and malformed Unicode. They retain exact case, spaces, Unicode, and literal percent
characters; they never trim or decode input. `ToEscapedPath` escapes segments independently for URLs.
An uninitialized key cannot be read. Supply the application's or provider's length limit explicitly.

`ObjectStoragePrefix` preserves exact listing semantics, including partial segments and trailing
slashes. Its empty/default value lists every object. A prefix is not interchangeable with an object
key. Provider length limits and filesystem containment checks still apply at the storage boundary.

```csharp
using SharedKernel.ObjectStorage;

var key = ObjectStorageKey.From("media/original.jpg", maxLength: 1024);
await store.Exists(key, ct);
await store.ListKeys(ObjectStoragePrefix.From("media/"), ct);
```

Typed overloads adapt to existing `IObjectStore` string contracts, so existing provider implementations
remain compatible. Write and upload request `Create` factories also accept typed keys. The keys are checked by
`ObjectStorageKeyValidator.IsValidRelativeKey`, which this package owns; it has no package dependency.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.ObjectStorage`. C# namespace: `SharedKernel.ObjectStorage`. Assembly/project identity: `SharedKernel.ObjectStorage`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.

## Inventory reconciliation

`ObjectInventoryReport.Compare` reports referenced keys missing from an observed inventory
and unreferenced objects with their observed modification time. It compares exact ordinal keys,
ignores blank references, and takes the first observation if the inventory repeats a key.
Use matching inventory and reference scopes. Report generation reads the supplied snapshots. The application owns current reference checks and permissions for cleanup.

`ObjectOrphanSweeper` runs the comparison against an `IObjectStore` and, when asked to delete,
removes only the orphans last modified at or before `now - orphanGracePeriod`, so an object that was
uploaded but is not yet referenced survives. `Sweep(prefix, referencedKeys, deleteOrphans, orphanGracePeriod, ct)`
returns the missing keys, the orphans, the deleted keys and an `ObjectDeleteFailure` per object that
could not be deleted (I/O, permission or invalid-operation errors); other exceptions propagate. The caller
passes the referenced keys it read after listing, and owns scheduling.
