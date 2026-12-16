using Aspire.Hosting;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>The protection material options that the tests share.</summary>
internal static class ProtectionOptions
{
    /// <summary>Describes the <c>Payments</c> feature of a test application.</summary>
    /// <param name="options">The options to fill.</param>
    public static void Configure(GeneratedProtectionMaterialOptions options)
    {
        options.ConfigurationSection = "Payments";
        options.ApplicationDirectoryName = "TestApp";
        options.CertificateSubject = "CN=Test local";
        options.AdditionalSettings["Payments:BusinessTimeZone"] = "UTC";
    }
}
