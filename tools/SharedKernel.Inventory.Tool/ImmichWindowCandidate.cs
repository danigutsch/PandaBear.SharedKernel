namespace SharedKernel.Inventory.Tool;

/// <summary>One identifier that is a candidate to leave its source, with the media files the reports hold for it and the reasons it is not proven.</summary>
/// <param name="id">The identifier.</param>
internal sealed class ImmichWindowCandidate(string id)
{
    /// <summary>Gets the identifier.</summary>
    internal string Id { get; } = id;

    /// <summary>Gets the reasons it is not proven; empty while nothing speaks against it.</summary>
    internal List<string> Gaps { get; } = [];

    /// <summary>Gets the media files, not sidecars, that the reports hold for it.</summary>
    internal List<string> Media { get; } = [];

    /// <summary>Gets or sets whether any report mentions it.</summary>
    internal bool Reported { get; set; }
}
