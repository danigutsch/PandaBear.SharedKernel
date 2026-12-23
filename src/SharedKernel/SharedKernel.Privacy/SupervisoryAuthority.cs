namespace SharedKernel.Privacy;

/// <summary>A data protection authority that a visitor can complain to.</summary>
public sealed class SupervisoryAuthority
{
    /// <summary>Gets or sets the name.</summary>
    public string? Name { get; set; }

    /// <summary>Gets or sets the page that takes complaints, an absolute <c>https</c> address.</summary>
    public Uri? ComplaintAddress { get; set; }

    /// <summary>Gets or sets the region the authority answers for, or <see langword="null"/> for none.</summary>
    public string? Region { get; set; }
}
