namespace SharedKernel.Privacy;

/// <summary>Where a feature sends visitor data: the categories of data, the processor that receives them and how long it keeps them.</summary>
public sealed class DataFlowDeclaration
{
    /// <summary>Gets the data flow of a feature that sends no data.</summary>
    public static DataFlowDeclaration None { get; } = new();

    /// <summary>Initializes the declaration.</summary>
    /// <param name="dataCategories">The categories of visitor data the feature sends, such as <c>page path</c>, or <see langword="null"/> for none.</param>
    /// <param name="processor">The party that receives the data, or <see langword="null"/> when none does.</param>
    /// <param name="retention">How long the processor keeps the data, or <see langword="null"/> when it is not kept or not known.</param>
    /// <exception cref="ArgumentException">A data category is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="retention"/> is not positive.</exception>
    public DataFlowDeclaration(IEnumerable<string>? dataCategories = null, ProcessorDeclaration? processor = null, RetentionPeriod? retention = null)
    {
        if (retention is { IsPositive: false })
        {
            throw new ArgumentOutOfRangeException(nameof(retention), "The retention must be greater than zero.");
        }

        var copy = dataCategories?.ToArray() ?? [];
        if (copy.Any(static text => string.IsNullOrWhiteSpace(text)))
        {
            throw new ArgumentException("A value is blank.", nameof(dataCategories));
        }

        DataCategories = copy;
        Processor = processor;
        Retention = retention;
    }

    /// <summary>Gets the categories of visitor data the feature sends.</summary>
    public IReadOnlyList<string> DataCategories { get; }

    /// <summary>Gets the party that receives the data, or <see langword="null"/> when none does.</summary>
    public ProcessorDeclaration? Processor { get; }

    /// <summary>Gets how long the processor keeps the data, or <see langword="null"/> when it is not kept or not known.</summary>
    public RetentionPeriod? Retention { get; }
}
