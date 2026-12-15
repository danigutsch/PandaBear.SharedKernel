# PandaBear.SharedKernel.Integrity

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Hashing and signing for integrity checks, on top of `System.Security.Cryptography`. It has no package dependency.

## Framed hashing

`FramedHash` hashes an ordered list of fields. Joining fields with a separator is ambiguous when a field holds the separator:
`("a\nb", "c")` and `("a", "b\nc")` join alike. Every field here is a marker byte and, for a present field, a four-byte big-endian
length followed by its bytes, so no field can move a boundary, and an absent field (`null`) differs from an empty one.

```csharp
// A request fingerprint: the same fields in the same order give the same digest.
var fingerprint = FramedHash.Sha256Hex(templateId, templateVersion);

// A content digest of mixed fields.
using var hash = FramedHash.Sha256();
var digest = hash.Append(formatName).Append(formatVersion).Append(exportedAt).Append(entry.TargetId).FinishHex();
```

- Text is hashed as UTF-8, unchanged: nothing is trimmed or normalized.
- `Guid` uses the hyphenated lowercase form, numbers the invariant decimal form, and `DateTimeOffset` the round-trip form with its
  offset, so an instant restated with another offset gives another hash.
- The result is lowercase hexadecimal (`FinishHex`) or raw bytes (`Finish`). One instance computes one result.
- `Matches` and `MatchesHex` compare with an expected value in fixed time, so the comparison does not tell how much of a guess was right.
- Order is part of the contract. Change the fields (for example append a format version first) when the meaning of a position changes.
- Hashing is not encryption: a low-entropy field can be guessed from its digest.

### Canonical JSON

`AppendCanonicalJson(value, typeInfo)` appends the canonical JSON of a typed value as one field. Object properties are written in
ordinal order at every depth and a number that fits `decimal` in its shortest invariant form (`1`, `1.0` and `1.00` agree), so a
fingerprint does not change when a serializer reorders members or a client sends another decimal scale. It takes source-generated
`JsonTypeInfo<T>`, which keeps it trim and AOT friendly. The serialized bytes are cleared after use, so a payment payload leaves no
copy behind. A number that does not fit `decimal` keeps its serialized form; arrays keep their order.

## HMAC signing keys

`HmacSigningKey` holds at least 32 bytes of secret material and a key identifier (1 to 64 ASCII letters, digits, `.`, `-` or `_`). The
material never leaves the type, and `ToString` names the key identifier and `[redacted]`, so a log line or an exception message cannot
leak it. `HmacSigningKey.TryCreate` returns `false` without stating either value.

`HmacKeyRing` holds one current key that signs and any number of verification-only keys, so a deployment can rotate its key and still
verify what the previous key signed. An artifact records the identifier of the key that signed it; verification finds that key with
`Find` and refuses an unknown identifier.

```csharp
using var signer = FramedHash.HmacSha256(ring.Current);
var tag = signer.Append(ring.Current.KeyId).Append(content).FinishHex();

// Later: find the key the artifact names, then verify in fixed time.
if (ring.Find(artifact.KeyId) is not { } key)
{
    return Refuse(); // unknown key
}

using var verifier = FramedHash.HmacSha256(key);
var authentic = verifier.Append(artifact.KeyId).Append(content).MatchesHex(artifact.Tag);
```

Sign the key identifier first, as above, so a tag cannot be replayed under another identifier. Keep keys outside the database that holds
the signed data.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Integrity`. C# namespace: `SharedKernel.Integrity`. Assembly/project identity: `SharedKernel.Integrity`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
