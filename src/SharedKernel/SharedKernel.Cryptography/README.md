# PandaBear.SharedKernel.Cryptography

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization. This library is not packed: shipping hand-written cryptography is a separate decision.

.NET 11 provides AES, HMAC, HKDF, PBKDF2 and RSA-OAEP but neither BLAKE2b nor Argon2. This library adds the two algorithms and the key scheme that the Bitwarden-compatible clients use, with no third-party package.

- `Blake2b` implements RFC 7693 (sequential mode, optional key, digests of 1 to 64 bytes).
- `Argon2id` implements RFC 9106 (version 0x13, any lanes, passes and memory inside `Argon2idLimits`, secret and associated data, tags of 4 to 1024 bytes) with one thread. It refuses parameters outside the limits before it allocates, zeroes the memory matrix when it finishes, and never puts input in an exception message.
- `BitwardenKeys` derives the master key (PBKDF2-SHA256 over the lower-case email, or Argon2id over its SHA-256), the server-side master password hash and the HKDF-Expand-SHA256 stretched encryption and MAC keys.
- `BitwardenEncString` encodes and decodes the type 2 string (AES-256-CBC with HMAC-SHA256): the MAC is verified first in constant time, and every failure raises the same message.
- `BitwardenRsa` generates RSA-2048 key pairs and wraps keys with the type 4 string (RSA-OAEP with SHA-1).
- `CryptographySelfTest` runs published vectors through the primitives and is meant to run before a key is chosen.

The Bitwarden key scheme (`BitwardenKdf`, `BitwardenKey`, `BitwardenKeys`, `BitwardenEncString`, `BitwardenRsa`) and `CryptographySelfTest` are public, so the inventory tool uses them like any other caller. `Blake2b` and `Argon2id` stay internal: the scheme is their only caller.

Correctness rests on known-answer vectors: RFC 9106 section 5.3, RFC 7693 appendix A, and tables produced by two independent implementations (OpenSSL 3 and Python `hashlib`) that the tests re-check without either tool installed.

The account email is used as the key-derivation salt after lower-casing; only ASCII addresses are guaranteed to derive the same key as other Bitwarden clients, which use full Unicode case mapping, so the Vaultwarden sync declaration refuses a non-ASCII address.
