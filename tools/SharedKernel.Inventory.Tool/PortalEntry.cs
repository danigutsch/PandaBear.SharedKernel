namespace SharedKernel.Inventory.Tool;

/// <summary>One service of the portal catalog.</summary>
/// <param name="Host">The DNS label under the domain; every URL is built from it.</param>
/// <param name="Auth">How a person proves who they are at this name: <c>oidc</c>, <c>forward_auth</c>, <c>self</c> or <c>none</c>.</param>
/// <param name="Tile">The label of the tile, or <see langword="null"/> when the service has none.</param>
/// <param name="Group">The portal section of the tile.</param>
/// <param name="Description">The line under the tile.</param>
/// <param name="Web">Whether the service serves a page a browser can use; when not, the tile has no link.</param>
/// <param name="Slug">The application slug of an identity-provider gate.</param>
/// <param name="Audience">Who may launch the application: <c>family</c> or <c>operator</c>.</param>
/// <param name="Note">The prose that the page carries as a comment above the tile.</param>
internal sealed record PortalEntry(string Host, string Auth, string? Tile, string? Group, string? Description, bool Web, string? Slug, string? Audience, string? Note);
