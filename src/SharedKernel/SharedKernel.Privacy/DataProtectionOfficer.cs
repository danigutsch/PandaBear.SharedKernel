namespace SharedKernel.Privacy;

/// <summary>The data protection officer of the operator.</summary>
public sealed class DataProtectionOfficer
{
    /// <summary>Gets or sets the name, or <see langword="null"/> when the notice gives only the contact.</summary>
    public string? Name { get; set; }

    /// <summary>Gets or sets the contact e-mail address.</summary>
    public string? Email { get; set; }
}
