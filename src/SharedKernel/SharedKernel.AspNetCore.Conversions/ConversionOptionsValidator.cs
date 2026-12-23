using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Checks <see cref="ConversionOptions"/> when the host starts; a failure names the setting, never a configured value.</summary>
internal sealed class ConversionOptionsValidator : IValidateOptions<ConversionOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, ConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.QueueCapacity is < 1 or > ConversionOptions.MaximumQueueCapacity)
        {
            return ValidateOptionsResult.Fail($"{nameof(ConversionOptions.QueueCapacity)} must be from 1 to {ConversionOptions.MaximumQueueCapacity}.");
        }

        if (options.ShutdownTimeout <= TimeSpan.Zero || options.ShutdownTimeout > ConversionOptions.MaximumShutdownTimeout)
        {
            return ValidateOptionsResult.Fail($"{nameof(ConversionOptions.ShutdownTimeout)} must be greater than zero and at most {ConversionOptions.MaximumShutdownTimeout}.");
        }

        return ValidateOptionsResult.Success;
    }
}
