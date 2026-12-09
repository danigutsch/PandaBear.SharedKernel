using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The access policy that a site declares for what its standby host publishes.</summary>
/// <param name="File">The observation, and the directory that every file reference is resolved under.</param>
/// <param name="Services">The service types and what each requires.</param>
/// <param name="TlsModes">The values that an entry's TLS posture may take.</param>
/// <param name="BindKeys">Which names in a stack's environment hold a published bind.</param>
/// <param name="Policy">The policy entries by name.</param>
internal sealed record StandbyAccessDeclaration(AccessFile File, ServiceVocabulary Services, IReadOnlyList<string> TlsModes, BindKeys BindKeys, JsonObject Policy);
