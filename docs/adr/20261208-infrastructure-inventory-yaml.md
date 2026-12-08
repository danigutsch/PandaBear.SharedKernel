# YAML input for infrastructure inventory

Accepted 2026-12-08.

The site inventory accepts repository-owned YAML. Host, network and role validation also runs for programmatically constructed inventories, so the parser belongs in a provider that depends on the model. The provider has to identify duplicate keys, bound nesting and reject unsupported structures before consumers generate artifacts.

## Decision

Use the SharpYaml 3.18.0 event parser with an explicit nesting limit. Map scalars, mappings and sequences to the versioned schema using explicit C# types. This API needs neither reflection-based deserialization nor generated serializers. Pin the version in central package management. The YAML provider's test lock records the content hash from NuGet. [Parser at the pinned revision](https://github.com/xoofx/SharpYaml/blob/9fc6b74674d46e38af6f7a8a65a609131840af8d/src/SharpYaml/Parser.cs)

| Parser reviewed | Maintenance evidence | Licence | Runtime dependency closure on the repository target |
| --- | --- | --- | --- |
| [SharpYaml 3.18.0](https://www.nuget.org/packages/SharpYaml/3.18.0) | 2026-11-24 release, following 3.17.0 on 2026-11-04 | MIT | None |
| [YamlDotNet 18.1.0](https://www.nuget.org/packages/YamlDotNet/18.1.0) | 2026-06-26 release with .NET 10 assets | MIT | None |
| [VYaml 1.6.1](https://www.nuget.org/packages/VYaml/1.6.1) | 2026-11-05 release | MIT | VYaml.Annotations 1.6.1 (MIT) |

The November parser evaluation exercised nested UTF-8 mappings and sequences with all three event APIs in trimmed and NativeAOT Linux x64 executables using SDK 11.0.100. It used SharpYaml 3.17.0. The updated 3.18.0 package retains the event API's configurable depth limit and selects the dependency-free .NET 10 asset. The object serializer is outside this provider's execution path. YamlDotNet also provides an event API, but the conventional object deserializer uses reflection. VYaml directly accepts UTF-8 bytes and adds an annotations assembly. [YamlDotNet deserializer builder](https://github.com/aaubry/YamlDotNet/blob/748334a8fa7c227740018b284b71ad95cc6b7fc7/YamlDotNet/Serialization/DeserializerBuilder.cs) · [VYaml parser guide](https://github.com/hadashiA/VYaml/blob/fcfad94680eaee42a0e9b4b6b8ffbfa53e6b432b/README.md#parser)

The reader accepts a single document. Duplicate fields, unknown fields, tags, anchors, aliases and complex keys are errors. Diagnostics from the parser omit source text because even the names of hosts and networks can be private.
