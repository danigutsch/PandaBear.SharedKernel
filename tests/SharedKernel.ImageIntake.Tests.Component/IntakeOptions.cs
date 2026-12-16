using SharedKernel.ImageProcessing;

namespace SharedKernel.ImageIntake.Tests.Component;

/// <summary>Builds intake options for the tests.</summary>
internal static class IntakeOptions
{
    /// <summary>Creates options with web default decode limits and a 1 MiB size limit.</summary>
    /// <param name="hooks">The hooks, if any.</param>
    /// <returns>The options.</returns>
    internal static ImageIntakeOptions Create(ImageIntakeHooks? hooks = null) => new()
    {
        MaxBytes = 1024 * 1024,
        DecodeLimits = ImageProcessingLimits.WebDefault,
        Hooks = hooks,
    };
}
