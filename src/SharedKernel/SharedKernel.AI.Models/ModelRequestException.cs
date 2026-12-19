using System.Net;

namespace SharedKernel.AI.Models;

/// <summary>A request to a model failed. The message never repeats what the provider wrote, because that can contain parts of the request.</summary>
public sealed class ModelRequestException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="ModelRequestException"/> class.</summary>
    public ModelRequestException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ModelRequestException"/> class with a message.</summary>
    /// <param name="message">The message.</param>
    public ModelRequestException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ModelRequestException"/> class with a message and a cause.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public ModelRequestException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Gets why the request failed, <see cref="ModelProblem.Unavailable"/> unless set.</summary>
    public ModelProblem Problem { get; init; } = ModelProblem.Unavailable;

    /// <summary>Gets the HTTP status, or <see langword="null"/> when there was no answer.</summary>
    public HttpStatusCode? Status { get; init; }

    /// <summary>Gets the provider's short code for the failure, or <see langword="null"/> when it gave none.</summary>
    public string? Code { get; init; }

    /// <summary>Gets when the provider takes requests again, or <see langword="null"/> when it did not say.</summary>
    public DateTimeOffset? RetryAt { get; init; }

    /// <summary>Gets what the request cost in US dollars although it failed, or <see langword="null"/> when the provider did not report it.</summary>
    public decimal? Cost { get; internal set; }

    /// <summary>Gets a value indicating whether the failure holds for every model of the provider, and not only for the one that was asked.</summary>
    public bool ConcernsProvider { get; init; }
}
