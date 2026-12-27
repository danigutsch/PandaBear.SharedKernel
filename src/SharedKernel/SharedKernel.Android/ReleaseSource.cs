using System.Text.Json.Nodes;

namespace SharedKernel.Android;

/// <summary>One app of a release policy.</summary>
/// <param name="Position">The position of the app, from 1.</param>
/// <param name="Name">The name of the app.</param>
/// <param name="Endpoint">The address of its release metadata, or <see langword="null"/> when the source is not supported.</param>
/// <param name="Selection">How releases of a GitHub app are selected, else <see langword="null"/>.</param>
/// <param name="Recorded">The recorded releases of a GitHub app, else <see langword="null"/>.</param>
/// <param name="Package">The package of an F-Droid app, else <see langword="null"/>.</param>
/// <param name="Problem">Why a GitHub or F-Droid app is not supported, without a value of the policy, else <see langword="null"/>.</param>
/// <param name="IsAcknowledged">Whether the policy accepts that the source is not supported.</param>
internal sealed record ReleaseSource(
    int Position, string Name, Uri? Endpoint, ReleaseSelection? Selection = null, JsonArray? Recorded = null, string? Package = null, string? Problem = null, bool IsAcknowledged = false);
