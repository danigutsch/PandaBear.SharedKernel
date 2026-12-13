using SharedKernel.Domain;
using SharedKernel.Results;

namespace SharedKernel.BuildingBlocks;

/// <summary>
/// An ABA routing number of a US bank with valid syntax and check digit; not proof that a bank uses it, nor of which transfers (ACH or
/// wire) it receives.
/// </summary>
/// <remarks>
/// A routing number is nine digits whose sum, weighted 3, 7 and 1 in turn, is a multiple of ten. The first two digits are 01 to 12 for
/// Federal Reserve districts, 21 to 32 for thrift institutions and 61 to 72 for electronic transactions. Two more prefixes exist, 00 for
/// the US government and 80 for traveler's checks; both are refused because no bank account receives a transfer through them.
/// </remarks>
public sealed class UsRoutingNumber : ValueObject
{
    /// <summary>The number of digits.</summary>
    public const int Length = 9;

    private const string NotValid = "US routing number is not valid.";

    private UsRoutingNumber(string value) => Value = value;

    /// <summary>Gets the nine digits. They are part of a recipient's bank details: do not log them.</summary>
    public string Value { get; }

    /// <summary>Creates a routing number from nine ASCII digits without spaces or punctuation.</summary>
    /// <param name="value">The canonical candidate, such as <c>021000021</c>.</param>
    /// <returns>A validated routing number, or <c>US routing number is not valid.</c> on the field <c>routingNumber</c>; the message
    /// never echoes the input.</returns>
    public static Result<UsRoutingNumber> Create(string? value) =>
        value is { Length: Length } && value.All(char.IsAsciiDigit) && HasAccountPrefix(value) && WeightedSum(value) % 10 == 0
            ? Result.Ok(new UsRoutingNumber(value))
            : Result.Invalid<UsRoutingNumber>(detail: NotValid, field: "routingNumber", message: NotValid);

    /// <summary>
    /// For persistence mappers: rebuilds a routing number from text this type produced earlier. It performs NO validation beyond null and
    /// blank checks and trimming, so a stored value that a newer rule rejects can still be loaded; never use it for user input.
    /// </summary>
    /// <param name="value">The stored value.</param>
    /// <returns>The routing number.</returns>
    /// <exception cref="ArgumentException"><paramref name="value"/> is <see langword="null"/>, empty or blank.</exception>
    public static UsRoutingNumber Restore(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        return new UsRoutingNumber(value.Trim());
    }

    /// <inheritdoc />
    public override string ToString() => "UsRoutingNumber [redacted]";

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }

    private static bool HasAccountPrefix(string digits) =>
        ((digits[0] - '0') * 10) + digits[1] - '0' is (>= 1 and <= 12) or (>= 21 and <= 32) or (>= 61 and <= 72);

    private static int WeightedSum(string digits)
    {
        ReadOnlySpan<int> weights = [3, 7, 1];
        var sum = 0;
        for (var index = 0; index < digits.Length; index++)
        {
            sum += (digits[index] - '0') * weights[index % weights.Length];
        }

        return sum;
    }
}
