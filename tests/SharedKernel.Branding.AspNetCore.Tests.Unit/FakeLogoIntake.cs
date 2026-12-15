using SharedKernel.Results;

namespace SharedKernel.Branding.AspNetCore.Tests.Unit;

/// <summary>A logo intake that returns a prepared result and records how often it ran.</summary>
internal sealed class FakeLogoIntake : IBrandingLogoIntake
{
    /// <summary>Gets the result the tests observe.</summary>
    public Result<BrandingLogo> Outcome { get; set; } = Result.Ok(BrandingLogo.FromEncodedBytes(new byte[] { 1, 2, 3 }));

    /// <summary>Gets the calls the tests observe.</summary>
    public int Calls { get; private set; }

    /// <summary>Process for the tests.</summary>
    public ValueTask<Result<BrandingLogo>> Process(Stream content, string? declaredContentType, CancellationToken ct)
    {
        Calls++;
        return ValueTask.FromResult(Outcome);
    }
}
