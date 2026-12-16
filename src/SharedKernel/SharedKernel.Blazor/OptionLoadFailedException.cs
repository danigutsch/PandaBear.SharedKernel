namespace SharedKernel.Blazor;

/// <summary>
/// Thrown by the loader of an <see cref="OptionPicker{TKey, TOption}"/> when it failed in a way that the user can be told about, such as
/// the copy that <see cref="HttpOutcomeMessages"/> gives a failed outcome. The picker shows <see cref="Exception.Message"/> as it is and
/// reports nothing, so the message must be fixed, caller-chosen copy and never text of the server.
/// </summary>
public sealed class OptionLoadFailedException : Exception
{
    /// <summary>Initializes the exception.</summary>
    public OptionLoadFailedException()
    {
    }

    /// <summary>Initializes the exception with the copy to show.</summary>
    /// <param name="message">The fixed user-facing copy.</param>
    public OptionLoadFailedException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes the exception with the copy to show and its cause.</summary>
    /// <param name="message">The fixed user-facing copy.</param>
    /// <param name="innerException">The cause.</param>
    public OptionLoadFailedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
