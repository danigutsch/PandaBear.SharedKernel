# SharedKernel.ObjectStorage.S3

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

S3-compatible provider for `SharedKernel.ObjectStorage`. It works with AWS S3, Cloudflare R2, and
S3-compatible servers such as SeaweedFS.

`AddS3ObjectStore(configure)` populates `S3ObjectStoreOptions` (bind a configuration section in the callback), validates them on start, and registers
`IObjectStore`. Supply `AccessKey` and `SecretKey` through a secret store. Pre-provision the private
bucket in production; `AutoProvisionBucket` is for local development only. `PublicBaseUri` is
independent of the authenticated endpoint. Presigned PUT tickets sign `Content-Type` and the exact
`Content-Length`, and last at most seven days.

`Put` checks the declared length and the SHA-256 checksum before it uploads, so it reads the content twice. Content that cannot
seek is first copied to memory, or to a private temporary file when it is larger than 1 MiB; the copy also lets the client repeat
a failed upload. The checksum is stored as object metadata and returned by `OpenRead`.

Traces come from the `SharedKernel.ObjectStorage.S3` activity source, which `tracing.AddInstrumentation()` from
`SharedKernel.Observability` exports, and carry only the operation name, as `sharedkernel.object_storage.operation`, and the exception
type of a failed operation, as `error.type` with an error status; bucket, object key, URL, request identifiers and provider messages
are never recorded. AWS SDK tracing is not registered, and HttpClient instrumentation is
suppressed while an operation runs, so path-style URLs cannot reach exporters.
Hosting a local SeaweedFS container belongs to `SharedKernel.Aspire.Hosting.SeaweedFs`.

`AddS3ObjectStoreHealthCheck()` registers a readiness check that lists at most one key and never creates the bucket; failure text never carries the endpoint, bucket, or provider message.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.ObjectStorage.S3`. C# namespace: `SharedKernel.ObjectStorage.S3`. Assembly/project identity: `SharedKernel.ObjectStorage.S3`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
