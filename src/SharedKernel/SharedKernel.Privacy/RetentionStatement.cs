namespace SharedKernel.Privacy;

/// <summary>How long the operator keeps a kind of data that no <see cref="ProcessingDeclaration"/> covers.</summary>
public sealed class RetentionStatement
{
    /// <summary>Gets or sets the kind of data, in words a visitor can read.</summary>
    public string? Label { get; set; }

    /// <summary>Gets or sets how long it is kept.</summary>
    public RetentionPeriod? Period { get; set; }
}
