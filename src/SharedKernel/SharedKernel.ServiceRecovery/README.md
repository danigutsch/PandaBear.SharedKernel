# Service recovery

Recover a site-declared Forgejo service and PostgreSQL database using the `service-recovery` .NET tool. The library consumes the selected inventory, reviewed Compose project, public backup recipients and explicit restoration identity.

`SyncthingRestore.Verify` verifies an offline restored Syncthing configuration against an independently known device ID and folder set. It checks the native certificate and key pair, Syncthing's SHA-256 device ID and check digits, and the device and folder registrations in the native XML. The result carries the count of native folder entries. Supply a trusted, quiesced restore directory on the system holding the key material.

Native Syncthing 2.1 enrollments use Ed25519. The verifier parses RFC 8410 PKCS#8 with the .NET DER reader, derives the public key from the private seed and compares it with the certificate in constant time. RSA and ECDSA use the platform X.509 provider. The pinned Bouncy Castle 2.7.0 package supplies the Ed25519 derivation primitive so the portable verifier can prove the pair offline on systems without an external cryptography executable. It is MIT licensed and has no transitive NuGet dependencies. [RFC 8410](https://www.rfc-editor.org/rfc/rfc8410.html#section-7) · [.NET Ed25519 API proposal](https://github.com/dotnet/runtime/issues/63174) · [Bouncy Castle C# 2.7.0](https://www.bouncycastle.org/resources/new-release-bouncy-castle-c-2-7-0/)

The dependency is scoped to the service-recovery library. The inventory model, YAML loader and AppHost can validate a device ID without loading the cryptographic restore provider.
