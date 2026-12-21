using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Testing.AspNetCore.Tests.Component;

/// <summary>States what a test expects of the configuration files a test host reads, in the caller's words.</summary>
internal static class ConfigurationFilesShouldExtensions
{
    /// <summary>Asserts that the host reads configuration files and none of them is watched for changes.</summary>
    /// <param name="services">The services of the host.</param>
    public static void ShouldNotWatchConfigurationFiles(this IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var configuration = (IConfigurationRoot)services.GetRequiredService<IConfiguration>();
        var files = configuration.Providers.OfType<FileConfigurationProvider>().ToArray();
        files.ShouldNotBeEmpty("the application reads appsettings files, so the check is not vacuous");
        files.ShouldAllSatisfy(provider => provider.Source.ReloadOnChange.ShouldBeFalse(), "a watched file costs an inotify instance");
    }
}
