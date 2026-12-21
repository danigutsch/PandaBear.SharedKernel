using Microsoft.Extensions.Options;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Named expectations on options validation results.</summary>
internal static class ValidateOptionsResultShouldExtensions
{
    /// <summary>Asserts that validation failed with a message that names the given subject, ignoring case.</summary>
    public static void ShouldFailMentioning(this ValidateOptionsResult result, string subject)
    {
        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain(subject, StringComparison.OrdinalIgnoreCase);
    }
}
