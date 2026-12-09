namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One record of a fake zone, in the fields the native API returns.</summary>
internal sealed class FakeDnsRecord
{
    /// <summary>Gets or sets the owner name.</summary>
    internal required string Name { get; set; }

    /// <summary>Gets or sets the record type.</summary>
    internal required string Type { get; set; }

    /// <summary>Gets or sets the time to live.</summary>
    internal int Ttl { get; set; } = 3600;

    /// <summary>Gets or sets the comment, or <see langword="null"/>.</summary>
    internal string? Comments { get; set; }

    /// <summary>Gets or sets whether the record is disabled.</summary>
    internal bool Disabled { get; set; }

    /// <summary>Gets or sets the address of an address record, or the text of any other.</summary>
    internal string Data { get; set; } = "";

    /// <summary>Renders the record as the native API does.</summary>
    internal string Json()
    {
        var comments = Comments is null ? "" : $$""","comments":"{{Comments}}" """;
        var data = Type == "A" ? $$"""{"ipAddress":"{{Data}}"}""" : $$"""{"text":"{{Data}}"}""";
        return $$"""{"name":"{{Name}}","type":"{{Type}}","ttl":{{Ttl}},"disabled":{{(Disabled ? "true" : "false")}}{{comments}},"rData":{{data}}}""";
    }
}
