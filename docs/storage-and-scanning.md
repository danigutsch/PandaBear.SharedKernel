# Object storage and malware scanning

This map separates the reusable library packages from the application policy a consuming repository keeps. A capability lives in
SharedKernel only when it is host-agnostic and carries no application business rule.

## Package responsibilities

| Concern | Package | Owns | Does not own |
| --- | --- | --- | --- |
| Bounded seekable content for multi-pass intake | `SharedKernel.IO` | `SeekableContent` lease with memory threshold and spill-to-disk | Request admission, size policy, storage |
| Image upload sanitizing | `SharedKernel.UploadSanitizing` | `ImageSanitizer`: JPEG, PNG and WebP recognized by content; Exif/GPS, XMP, IPTC, comments and text chunks removed without re-encoding; header dimensions; size and dimension limits; animation detection and optional refusal; opt-in AVIF (structure and size checked, metadata kept) | Which uploads are images, naming, storage, scanning, decoding |
| Font upload validation | `SharedKernel.UploadSanitizing` | `FontSanitizer`: WOFF2 recognized by content; header, table directory (UIntBase128, transform versions) and data blocks checked; collections refused; size limit; bytes returned unchanged | Which uploads are fonts, naming, storage, scanning, decoding the font data |
| Object-key validation | `SharedKernel.ObjectStorage` | `ObjectStorageKeyValidator`: relative, slash-delimited keys without dot segments, bounded length | Key layout, variants, naming rules |
| Object-store contract | `SharedKernel.ObjectStorage` | `IObjectStore`, write, read, list, delete, direct-upload tickets, metadata carriers, and the length and checksum check every store applies (`VerifiedObjectContent`) | Provider behavior, key policy, publishing |
| S3-compatible provider | `SharedKernel.ObjectStorage.S3` | `AddS3ObjectStore`, options validation, presigned PUT tickets, traces without bucket or key tags, `AddS3ObjectStoreHealthCheck` | Hosting a server, access policy, application metadata |
| Object-store test double | `SharedKernel.Testing.ObjectStorage` | `InMemoryObjectStore`: the S3 provider's key, missing-object, listing and ticket contract in memory, call recording, failure injection, discarded writes | Application key layout, provider-specific behavior beyond that contract |
| Scanner contract | `SharedKernel.MalwareScanning` | `IMalwareScanner` over a stream and length, a verdict without daemon text, names, or bytes | Which uploads are scanned, what a rejection means |
| ClamAV provider | `SharedKernel.MalwareScanning.ClamAv` | `zINSTREAM` client, fail-closed `Failed` status, scan telemetry, `AddClamAvHealthCheck` | Container hosting, upload policy |
| Scanner test doubles | `SharedKernel.Testing.MalwareScanning` | `TestMalwareScanner` (clean, infected, throwing, recording, content handling) and `MalwareScanGate` for blocked scans | Application scan policy, a real daemon |
| Local ClamAV hosting | `SharedKernel.Aspire.Hosting.ClamAv` | Aspire resource, image tag, `PING` readiness check | Runtime health of a deployed app |
| Local SeaweedFS hosting | `SharedKernel.Aspire.Hosting.SeaweedFs` | Aspire resource, endpoints, credential parameters (`WithAccessKey`, `WithSecretKey`), child buckets (`AddBucket`), master and S3 readiness checks | S3 client behavior |

Application policy stays in the consuming repository: media metadata, upload size and type rules, which uploads are scanned,
tour or content links, publishing and public-visibility rules, accessibility workflows, and processing pipelines.

## Health checks

Both runtime checks register on `IHealthChecksBuilder` and add no host dependency beyond
`Microsoft.Extensions.Diagnostics.HealthChecks`.

- `AddClamAvHealthCheck(name = "clamav", failureStatus, tags)` sends `zPING\0` to the daemon that
  `AddConfiguredClamAvMalwareScanner` configured and expects `PONG\0` within the configured scan timeout. It reports healthy
  without contacting a daemon when scanning is explicitly disabled for a development, test, or testing host.
- `AddS3ObjectStoreHealthCheck(name = "object-storage", failureStatus, tags)` lists at most one key of the configured bucket. It
  never creates the bucket, so a missing bucket is unhealthy even when `AutoProvisionBucket` is set.

Failure descriptions are fixed strings. They never include a host, port, endpoint, bucket, object key, daemon response, or
provider message, and the result carries no exception. Caller cancellation propagates; only the scan timeout is a health failure.

## Aspire resource baseline

Every hosting resource follows the official Aspire resource shape where it applies:

| Resource | Readiness check | Data volume and bind mount | Fixed host port | Opt-in UI |
| --- | --- | --- | --- | --- |
| ClamAV | `PING`/`PONG` | yes | yes | not applicable |
| SeaweedFS | master and S3 gateway | yes | yes | Filer UI (`WithFilerUi`) |
| Grafana | HTTP | yes | yes | Grafana itself |
| Loki | HTTP | yes, data below `/loki` | yes | not applicable |
| Tempo | HTTP, port 3200 | yes, data below `/var/tempo` | yes (OTLP gRPC port) | not applicable |
| Prometheus | HTTP | yes | yes | Prometheus itself |
| OpenTelemetry collector | from CommunityToolkit.Aspire.Hosting.OpenTelemetryCollector | not applicable | not applicable | not applicable |
| k6 scenario | not applicable (explicit-start job) | not applicable | not applicable | web dashboard (`WithWebDashboard`) |

Loki and Tempo take their storage paths from the configuration file the consumer supplies, so that file must store data
below the folder the volume mounts. The Tempo readiness check uses the Tempo default `http_listen_port` 3200. UI endpoints
exist only in run mode and never in publish manifests.

The ClamAV hosting package keeps its own `PING` check instead of reusing the runtime check, because a hosting package must
not depend on the provider package.

## Consumer prerequisites

- Register the scanner and store first: `AddConfiguredClamAvMalwareScanner` and `AddS3ObjectStore`. Each health check resolves
  their registrations and fails at first use when they are missing.
- Pre-provision the private bucket in production and supply `AccessKey` and `SecretKey` through a secret store.
- Treat `MalwareScanStatus.Failed` as a rejection (fail closed).
- Consume a validated candidate from a configured local or private feed; registry publication remains deferred.

## Validation evidence

- `tests/SharedKernel.ObjectStorage.S3.Tests.Unit` covers the store, upload tickets, options, telemetry, and the health check against
  a fake S3 client, and the object-key validator.
- `tests/SharedKernel.MalwareScanning.ClamAv.Tests.Component` covers verdicts, fail-closed behavior, configuration, and the health check
  against a loopback daemon double.
- `tests/SharedKernel.Testing.ObjectStorage.Tests.Unit` covers the in-memory object store's contract, recording, and failure injection.
