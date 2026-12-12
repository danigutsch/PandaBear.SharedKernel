# File and stream intake

Use one forward streaming pass when validation and the destination allow it. Keep request cancellation,
size limits, content validation, malware checks, and authorization in the host. Reject oversized input
while reading; Content-Length and Stream.Length are hints, not substitutes for counting received bytes.
Do not log payloads, original filenames, temporary paths, or upload credentials.

Buffer only bounded small content. Spool when a non-seekable input needs independent sequential passes
such as signature validation, scanning, decoding, hashing, and storage. Rewind explicitly before each
pass. Do not duplicate byte arrays or add a second copy merely because an API accepts ReadOnlyMemory.
Wrap bytes already in memory with `System.IO.ReadOnlyMemoryStream` instead of copying them into a `MemoryStream`.
Use seekable input directly only when the caller controls its lifetime, size, position, and concurrent use;
`SeekableContent.Create` does this for seekable input at position zero and bounds it with one counting pass.

Memory mapping is for measured random access to an existing local file whose lifetime is controlled.
A network request is not a local file and cannot be mapped directly. Creating a file solely to map a
sequential upload adds I/O and lifetime complexity. Prefer ordinary stream reads unless measurements
of the actual workload justify mapping. Do not bypass malware scanning or validation with a faster path.

## SeekableContent

`SharedKernel.IO.SeekableContent` in `PandaBear.SharedKernel.IO` is one concrete lease with no runtime
package dependencies. `Create(Stream source, long maxLength, int memoryThreshold, CancellationToken ct)`
leaves source open and returns `Content` positioned at zero with `Length` equal to the content length.
A non-seekable source, or a seekable one not at position zero, is copied from its current position and the
lease owns only the copy. A seekable source at position zero is passed through: one bounded counting pass
(pooled buffer, `maxLength` enforced on actual bytes) checks that the count equals `Length`, rewinds, and
`Content` is the source instance itself. The lease never disposes a source. Its `Position` is shared mutable
state, so the caller must not use the source concurrently or after the lease, and must not rely on the
source being unchanged between the count and later passes. Dispose the lease after all passes. The stream
is mutable, intended for sequential use by cooperating callers, and must not escape the lease lifetime.
A seekable source at a non-zero position spools so that `Position = 0` rewinds and `Length` stay correct. The lease has no interfaces,
DI registrations, factories, extension surfaces, caching, or custom exception hierarchy.

`maxLength` counts actual copied bytes; zero accepts only empty input. Oversize input throws
`InvalidDataException` after at most one extra byte is consumed. Negative limits fail before reads.
Empty input is valid here; minimum lengths and file formats are host policy. Copy failures and cancellation
clean up the partial copy; they never dispose source, and a copy never rewinds it, so retrying needs a new
source or caller rewind. A failed pass-through restores the source to position zero. A `Length` that
disagrees with the bytes read throws `InvalidDataException`.

The memory threshold bounds content retained in memory, not total process allocations: the fixed copy
buffer, stream bookkeeping, and transient memory during growth also count. Spill before writing a chunk
that would cross the threshold. Temporary files use random names, exclusive CreateNew, no sharing,
owner-only Unix permissions, and DeleteOnClose. Disposal is required, including failure paths. Abrupt host
termination and operating-system failures are outside the lease's guaranteed cleanup boundary; hosts own
private temp-volume provisioning, disk quotas, admission limits, and crash recovery. Avoid untrusted temp
directories. Do not infer an application-wide threshold from one developer-machine result.

## Adoption

A typical multi-pass case is a media upload that validates the header, scans, decodes, hashes, and stores
the content. Copying it into a `MemoryStream`, even with a maximum length, keeps the complete accepted payload
in managed memory; the lease spills to a temporary file past its threshold. An import that can stay
single-pass, such as a CSV import, keeps streaming. Adoption and its compatibility tests belong to the
consuming application.

A consuming upload/import flow uses:

```csharp
await using var lease = await SeekableContent.Create(input, maxLength, memoryThreshold, ct);
var content = lease.Content;
// Validate bounded header, scan, decode, hash, and store sequentially.
// Set content.Position = 0 before each new pass.
```

Translate oversize failures at the application boundary to its validation result. Preserve
actual-length comparison, minimum length, scanning status, decoded image limits, transaction ordering,
and storage compensation. A helper that accepts a `MemoryStream` specifically needs an explicit change to
`Stream` and application tests.

## Analyzer enforcement

The optional `PandaBear.SharedKernel.IO.Analyzers` package reports `SKIO001` when `Stream.CopyTo[Async]`
into a `MemoryStream` or `StreamReader.ReadToEnd[Async]` consumes `IFormFile.OpenReadStream()`,
`HttpRequest.Body`, or `HttpContent.ReadAsStream[Async]`, and when `HttpContent.ReadAsByteArrayAsync` is
called, without a `Length` or `ContentLength` comparison in the same member. It reports `SKIO002` for a loop
that reads a stream and writes each chunk into a `MemoryStream` without a non-zero relational comparison
(a running total against a maximum). Both steer to `SeekableContent.Create`. A host-owned request size
limit is not visible to the analyzer; suppress or configure severity where the host enforces it.
See the [package README](../src/SharedKernel/SharedKernel.IO.Analyzers/README.md).

## Evidence and verification

The real HTTP comparison and its limitations live in
[the IO benchmark](../benchmarks/SharedKernel.IO.Benchmarks/README.md). Focused lease tests cover
non-seekable and seekable input, pass-through identity, exact and exceeded limits, cancellation, and cleanup. No claim of packed NativeAOT
execution or Windows execution follows from analyzer compatibility alone.
