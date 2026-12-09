# Service recovery

Recover a site-declared Forgejo service and PostgreSQL database using the `service-recovery` .NET tool. The library consumes the selected inventory, reviewed Compose project, public backup recipients and explicit restoration identity.

`SyncthingRestore.Verify` verifies an offline restored Syncthing configuration against an independently known device ID and folder set. It checks the native certificate and key pair, Syncthing's SHA-256 device ID and check digits, and the device and folder registrations in the native XML. The result carries the count of native folder entries. Supply a trusted, quiesced restore directory on the system holding the key material.

Native Syncthing 2.1 enrollments use Ed25519. The restore verifier derives the certificate's public key from the restored RFC 8410 PKCS#8 seed with Bouncy Castle's RFC 8032 primitive. ECDSA and RSA TLS pairs use the platform X.509 provider. The pinned Bouncy Castle 2.7.0 package is MIT licensed and has no transitive NuGet dependencies. [Bouncy Castle C# 2.7.0](https://www.bouncycastle.org/resources/new-release-bouncy-castle-c-2-7-0/)

The dependency is scoped to the service-recovery library. The inventory model, YAML loader and AppHost can validate a device ID without loading the cryptographic restore provider.
