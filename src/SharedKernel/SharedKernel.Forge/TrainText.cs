using System.Globalization;

namespace SharedKernel.Forge;

/// <summary>The words that the train uses for states and numbers.</summary>
internal static class TrainText
{
    /// <summary>Returns the word for a state of the checks.</summary>
    public static string Of(CheckState state) => state switch
    {
        CheckState.None => "none",
        CheckState.Pending => "pending",
        CheckState.Success => "success",
        CheckState.Failure => "failure",
        CheckState.Cancelled => "cancelled",
        CheckState.Contradicted => "contradicted",
        _ => "unknown",
    };

    /// <summary>Returns the numbers in order, each with its number sign.</summary>
    public static string Numbers(IEnumerable<long> numbers) =>
        string.Join(", ", numbers.Order().Select(static number => string.Create(CultureInfo.InvariantCulture, $"#{number}")));
}
