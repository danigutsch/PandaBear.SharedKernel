# PandaBear.SharedKernel.Cryptography

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

This package holds two things:

- **Secrets at rest**: a purpose-bound protector with a key ring, for values that are stored for good, such as a database column. It uses `System.Security.Cryptography.AesGcm` (AES-256-GCM) and adds no algorithm of its own.
- **The Bitwarden-compatible client key scheme**, with hand-written BLAKE2b and Argon2id. Read [Hand-written algorithms](#hand-written-algorithms) before you rely on it.

It is NativeAOT- and trimming-compatible and uses no reflection. Its one package dependency is `Microsoft.Extensions.Options.ConfigurationExtensions`, for the options, their validation when the host starts, the configuration abstractions and the service registration.

## Secrets at rest

```csharp
builder.Services.AddSecretProtection(builder.Configuration.GetSection("Secrets"));
```

```csharp
public sealed class ApiTokenStore(ISecretProtectorProvider secrets)
{
    private readonly ISecretProtector protector = secrets.CreateProtector("Accounts.ApiToken");

    public string ToColumn(string token) => protector.ProtectText(token);

    public string FromColumn(string stored) => protector.UnprotectText(stored);
}
```

- `ProtectText` and `UnprotectText` use Base64 for a text column; `Protect` and `Unprotect` use bytes for a binary column. `Unprotect` returns a new array, which the caller clears.
- The purpose separates uses of one key ring: a value protected for one purpose is refused for another. Name it after the table and column, and never change it while values are stored. It is not secret.
- Every unreadable value raises `SecretProtectionException` (a `CryptographicException`) with one message, whether the value is malformed, truncated or altered, names a key that the ring does not hold, or was protected for another purpose. The message never holds key material or plaintext.
- Without a host, create `new SecretProtectorProvider(Options.Create(options))`; it validates the ring and throws `OptionsValidationException` for a bad one. Dispose it to clear the decoded keys.

### Key ring

```json
{
  "Secrets": {
    "CurrentKeyId": "2026-12",
    "Keys": [
      { "Id": "2026-12", "Key": "<32 bytes as Base64>" },
      { "Id": "2026-01", "Key": "<32 bytes as Base64>" }
    ]
  }
}
```

`AddSecretProtection(IConfiguration)` reads `CurrentKeyId` and each `Id` and `Key` of `Keys` by name, without reflection; `AddSecretProtection(Action<SecretProtectionOptions>)` sets the ring in code. New values use the current key; a stored value is read with the key that it names. The ring is read once: restart the host to change it.

A key id has 1 to 32 characters of `A-Z`, `a-z`, `0-9`, `.`, `_` and `-`. Ids are distinct, every key is exactly 32 bytes, and the current id names a key. When the host starts, the ring is validated and a probe is protected and unprotected with every key, so a bad ring stops the host at start. A failure names a key by its valid id and never prints key text.

Generate a key with either command:

```sh
openssl rand -base64 32
```

```powershell
[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
```

### Rotation

1. Generate a key and add it to `Keys` under a new id. Keep every older key.
2. Set `CurrentKeyId` to the new id and restart every instance. Old values are still read; new values use the new key.
3. Protect the stored values again: for each value where `UsesCurrentKey` is `false`, store the result of `ReprotectText` (or `Reprotect`). `UsesCurrentKey` reads the key id in the header only and does not authenticate the value; `Reprotect` does. `true` therefore does not mean that a value can be read: an altered value, a value for another purpose and a value protected under another key with the same id all answer `true`, and only `Unprotect` or `Reprotect` refuses them. Use the answer to choose what to protect again, never to decide that a value is intact.
4. Remove an old key from `Keys` only when no stored value, backup that you may restore, or replica names it. A value that names a removed key cannot be read.

Never reuse an id for another key.

### Payload format

| Offset | Length | Content |
| --- | --- | --- |
| 0 | 1 | Version `0x02`: AES-256-GCM, 12-byte nonce, 16-byte tag |
| 1 | 1 | Key id length `L`, 1 to 32 |
| 2 | `L` | Key id, ASCII |
| 2 + `L` | 12 | Nonce, random for every value |
| 14 + `L` | `n` | Ciphertext, as long as the plaintext |
| 14 + `L` + `n` | 16 | Tag |

The associated data is the header (version, key id length and key id) followed by the UTF-8 bytes of the purpose, so neither can be exchanged. The text form is the standard Base64 of these bytes. A value is 30 + `L` bytes longer than its plaintext.

The version is never `0x01`, so a store that already holds values in a layout that starts with `0x01` can route by the first byte. In text form a version `0x02` payload starts with `Ag`, `Ah` or `Ai`, and a payload that starts with `0x01` starts with `AQ` to `Af`.

A later algorithm gets a new version byte. Its reader is added beside this one and chosen by that byte, so values of both versions are read side by side while new values use the newer one, and `Reprotect` moves the old ones. This version's layout does not change.

### When to use ASP.NET Core Data Protection instead

Use Data Protection for short-lived payloads that the system can recreate, such as cookies, antiforgery tokens and bearer tokens: it manages and rotates its own keys. Microsoft states that the data protection APIs ["aren't primarily intended for indefinite persistence of confidential payloads"](https://learn.microsoft.com/aspnet/core/security/data-protection/introduction#design-philosophy), and that unprotecting a payload whose key was revoked [throws, which "could lead to unacceptable data loss"](https://learn.microsoft.com/aspnet/core/security/data-protection/consumer-apis/dangerous-unprotect) for persisted payloads. Use this protector when the value must stay readable for as long as the row exists and you keep the keys yourself.

### What is not covered

- **Key storage.** The keys come from configuration, so keep them in a secret store, never in source control, and back them up: a value whose key is lost cannot be recovered. Configuration holds each key as a string, which cannot be cleared from memory; the decoded bytes are cleared when the provider is disposed.
- **Values per key.** A nonce is 96 random bits. [NIST SP 800-38D](https://csrc.nist.gov/pubs/sp/800/38/d/final), section 8.3, limits one key to 2^32 (about 4.29 billion) protected values with random nonces. Nothing counts them here; rotate the key well before that number. `Reprotect` counts as a new value.
- **Length.** A payload reveals the length of its plaintext.
- **Searching.** Two protections of one value differ, so a protected column cannot be compared or indexed.
- **Audit.** The AES-GCM implementation is the platform's. The payload format and the code around it have not been independently audited.

## Hand-written algorithms

.NET 11 provides AES, HMAC, HKDF, PBKDF2 and RSA-OAEP but neither BLAKE2b nor Argon2. This package adds the two algorithms and the key scheme that the Bitwarden-compatible clients use, with no third-party package.

**BLAKE2b, Argon2id and the Bitwarden-compatible scheme are hand-written implementations. They are checked against the published test vectors and against independent implementations, and they have not been independently audited.** Prefer a platform or audited implementation where one exists.

- `Blake2b` implements RFC 7693 (sequential mode, optional key, digests of 1 to 64 bytes).
- `Argon2id` implements RFC 9106 (version 0x13, any lanes, passes and memory inside `Argon2idLimits`, secret and associated data, tags of 4 to 1024 bytes) with one thread. It refuses parameters outside the limits before it allocates, zeroes the memory matrix when it finishes, and never puts input in an exception message.
- `BitwardenKeys` derives the master key (PBKDF2-SHA256 over the lower-case email, or Argon2id over its SHA-256), the server-side master password hash and the HKDF-Expand-SHA256 stretched encryption and MAC keys.
- `BitwardenEncString` encodes and decodes the type 2 string (AES-256-CBC with HMAC-SHA256): the MAC is verified first in constant time, and every failure raises the same message.
- `BitwardenRsa` generates RSA-2048 key pairs and wraps keys with the type 4 string (RSA-OAEP with SHA-1).
- `CryptographySelfTest` runs published vectors through the primitives and is meant to run before a key is chosen.

The Bitwarden key scheme (`BitwardenKdf`, `BitwardenKey`, `BitwardenKeys`, `BitwardenEncString`, `BitwardenRsa`) and `CryptographySelfTest` are public. `Blake2b` and `Argon2id` stay internal: the scheme is their only caller.

Correctness rests on known-answer vectors in `SharedKernel.Cryptography.Tests.Unit`:

| Algorithm | Vector | Test |
| --- | --- | --- |
| Argon2id | RFC 9106 section 5.3 | `Argon2idVectorTests.Matches_the_rfc_9106_section_5_3_vector_with_secret_and_associated_data` |
| Argon2id | Tags computed by OpenSSL 3 | The other tests of `Argon2idVectorTests` |
| BLAKE2b | RFC 7693 appendix A | `Blake2bTests.Matches_the_rfc_7693_appendix_a_vector` |
| BLAKE2b | Digests computed by an independent implementation | `Blake2bTests.Matches_the_oracle_at_every_length_with_and_without_a_key` |
| Bitwarden scheme | Keys and hashes computed by OpenSSL 3 and Python | `BitwardenKeysTests.Every_scheme_vector_matches_for_both_key_derivation_functions` |
| Secrets at rest | A payload with a fixed key and nonce | `SecretProtectorTests.A_fixed_key_and_nonce_give_the_documented_bytes` |

The tests re-check the tables of the two independent implementations without either tool installed.

The account email is used as the key-derivation salt after lower-casing; only ASCII addresses are guaranteed to derive the same key as other Bitwarden clients, which use full Unicode case mapping, so the Vaultwarden sync declaration refuses a non-ASCII address.
