using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The only facts about a live object that a report or export carries: never a raw object, because a provider holds its client secret.</summary>
/// <param name="Kind">The name of the kind.</param>
/// <param name="Identity">The identifying name, slug or domain.</param>
/// <param name="Managed">The owner that Authentik records for a system object, or <see langword="null"/>.</param>
/// <param name="Verdict">How the declaration accounts for the object.</param>
internal sealed record AuthentikObjectRow(string Kind, string Identity, string? Managed, AuthentikVerdict Verdict)
{
    /// <summary>Gets the verdict as it appears in an export.</summary>
    internal string VerdictText => Verdict switch
    {
        AuthentikVerdict.Declared => "declared",
        AuthentikVerdict.Managed => "managed",
        AuthentikVerdict.LiveOnly => "live-only",
        _ => "unaccounted"
    };

    /// <summary>Creates the exported projection of the row.</summary>
    internal JsonObject Projected() => new() { ["kind"] = Kind, ["identity"] = Identity, ["managed"] = Managed, ["verdict"] = VerdictText };
}
