using System.CommandLine;
using System.Globalization;
using System.Numerics;

namespace SharedKernel.CommandLine;

/// <summary>
/// An option whose value is a number written the same way on every machine: an optional sign, digits, an optional <c>.</c>
/// decimal point and an optional exponent, read with the invariant culture. A thousands separator is a parse error.
/// System.CommandLine's own parser reads the machine's culture and accepts thousands separators, so <c>2,5</c> would be 25
/// everywhere and <c>2.5</c> would be 25 on a German machine. For a floating-point type, <c>Infinity</c> and <c>NaN</c> parse
/// in every culture, so the command decides whether to refuse them.
/// </summary>
/// <typeparam name="TNumber">The number type, such as <see cref="double"/> or <see cref="decimal"/>.</typeparam>
public sealed class NumberOption<TNumber> : Option<TNumber>
    where TNumber : struct, INumberBase<TNumber>
{
    /// <summary>Creates the option.</summary>
    /// <param name="name">The option name, such as <c>--timeout</c>.</param>
    /// <param name="description">The help text.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public NumberOption(string name, string description)
        : base(name)
    {
        ArgumentNullException.ThrowIfNull(description);
        Description = description;
        InvalidMessage = $"{name} requires a number with an optional '.' decimal point and no thousands separator, such as 2.5.";
        CustomParser = result =>
        {
            var value = result.Tokens is [.., var token] ? token.Value : string.Empty;
            if (TNumber.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            {
                return number;
            }

            result.AddError(InvalidMessage);
            return default;
        };
    }

    /// <summary>Gets the parse error for a value that is not such a number.</summary>
    public string InvalidMessage { get; }
}
