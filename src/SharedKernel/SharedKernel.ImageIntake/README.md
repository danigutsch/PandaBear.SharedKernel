# SharedKernel.ImageIntake

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

One safe intake for an uploaded raster image. It composes `SharedKernel.IO`, `SharedKernel.MalwareScanning`,
`SharedKernel.UploadSanitizing` and `SharedKernel.ImageProcessing`, so an application states its limits once instead of
repeating the pipeline.

```csharp
var result = await ImageUploadIntake.Process(
    file.OpenReadStream(),
    file.ContentType,
    scanner,
    new ImageIntakeOptions
    {
        MaxBytes = 5 * 1024 * 1024,
        DecodeLimits = ImageProcessingLimits.WebDefault,
        RejectAnimation = true,
        Hooks = new ImageIntakeHooks { StageCompleted = metrics.Record, ScannerFailed = logger.ScannerFailed },
    },
    ct);

if (result.Image is { } image)
{
    // image.Bytes are sanitized; image.MediaType carries the canonical media type and file extension.
}
```

## Order and why

1. The declared type is checked first. It compares a header value and parses nothing. The accepted types come from
   `RasterImageMediaType`, so the media-type and extension tables are not repeated in the application. AVIF is accepted only
   when `AllowAvif` is set, because the sanitizer keeps the metadata of an AVIF.
2. The upload is spooled with a size bound (`MaxBytes`, `SpoolMemoryThresholdBytes`). An empty or too large upload is
   `InvalidLength`.
3. The raw bytes are scanned with `ScanUpload`. A rejected scan is `ScanRejected`; a scanner that is down or throws is
   `ScannerUnavailable` and the exception goes to the `ScannerFailed` hook. The scan runs before anything parses the
   bytes: the sanitizer and the decoder read an attacker-chosen structure, so running either on bytes that no scanner has
   seen exposes that parser to content the scanner would have refused. Sanitizing first, as one of the applications that this
   package replaces did, also scans bytes that the sanitizer has already rewritten, which is not what the upload contained.
4. The bytes are sanitized (metadata removed). A file that is not an image, is damaged, is animated while animation is
   refused, or is too wide or tall is `NotAnImage`, `Malformed`, `Animated` or `DimensionsTooLarge`.
5. The recognized format must equal the declared type, otherwise `TypeMismatch`.
6. The sanitized bytes are probed against `DecodeLimits` (width, height, pixel count) without a full decode. A failure is
   `Undecodable`.

`Process` returns an `ImageIntakeResult` with an `ImageIntakeStatus` and, for `Accepted`, an `AcceptedImage` (the sanitized
bytes, the `RasterImageMediaType`, width, height, whether metadata was removed and the scan verdict). The status is the only
output the application maps to its own messages and status codes. Cancellation propagates as `OperationCanceledException`.

`ImageIntakeHooks.StageCompleted` reports the duration of the spool, scan, sanitize and probe stages for metrics.
Application policy such as a minimum width, a duplicate fingerprint or a re-encode stays with the application and works on
`AcceptedImage`.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.ImageIntake`. C# namespace: `SharedKernel.ImageIntake`. Assembly/project identity: `SharedKernel.ImageIntake`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
