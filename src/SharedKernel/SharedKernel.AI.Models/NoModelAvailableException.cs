namespace SharedKernel.AI.Models;

/// <summary>No chosen model can take the request under the current rules.</summary>
public sealed class NoModelAvailableException : Exception
{
    private const string DefaultMessage = "No chosen model can take the request under the current rules.";

    /// <summary>Initializes a new instance of the <see cref="NoModelAvailableException"/> class.</summary>
    public NoModelAvailableException()
        : this(DefaultMessage)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="NoModelAvailableException"/> class with a message.</summary>
    /// <param name="message">The message.</param>
    public NoModelAvailableException(string message)
        : base(message) => Rejections = [];

    /// <summary>Initializes a new instance of the <see cref="NoModelAvailableException"/> class with a message and a cause.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public NoModelAvailableException(string message, Exception innerException)
        : base(message, innerException) => Rejections = [];

    /// <summary>Initializes a new instance of the <see cref="NoModelAvailableException"/> class with the reasons.</summary>
    /// <param name="rejections">Why each chosen model was not used; empty when no model is chosen.</param>
    /// <exception cref="ArgumentNullException"><paramref name="rejections"/> is <see langword="null"/>.</exception>
    public NoModelAvailableException(IReadOnlyList<ModelRejection> rejections)
        : base(DefaultMessage)
    {
        ArgumentNullException.ThrowIfNull(rejections);
        Rejections = rejections;
    }

    /// <summary>Gets why each chosen model was not used; empty when no model is chosen.</summary>
    public IReadOnlyList<ModelRejection> Rejections { get; }

    /// <summary>Gets when the first model can be tried again, or <see langword="null"/> when that takes a change in the rules or the settings.</summary>
    public DateTimeOffset? RetryAt => Rejections.Min(rejection => rejection.RetryAt);
}
