using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace SharedKernel.ServiceDefaults;

/// <summary>Reads the deployment-owned settings of <see cref="ServiceDefaultsOptions"/> from configuration.</summary>
internal static class ServiceDefaultsSettings
{
    private const string HealthHostsKey = "HealthHosts";
    private const string HealthPortsKey = "HealthPorts";
    private const string HealthCacheDurationKey = "HealthCacheDuration";
    private const string AllowedServiceSchemesKey = "AllowedServiceSchemes";
    private const string RefusalWhileStoppingKey = "RefusalWhileStopping";

    /// <summary>Applies the values of the <see cref="ServiceDefaultsOptions.SectionName"/> section to the options.</summary>
    /// <param name="configuration">The host configuration.</param>
    /// <param name="options">The options to change.</param>
    /// <exception cref="InvalidOperationException">A value cannot be read as its type.</exception>
    public static void Apply(IConfiguration configuration, ServiceDefaultsOptions options)
    {
        var section = configuration.GetSection(ServiceDefaultsOptions.SectionName);
        foreach (var host in Values(section.GetSection(HealthHostsKey)))
        {
            options.HealthHosts.Add(host);
        }

        foreach (var scheme in Values(section.GetSection(AllowedServiceSchemesKey)))
        {
            options.AllowedServiceSchemes.Add(scheme);
        }

        var ports = section.GetSection(HealthPortsKey);
        foreach (var port in Values(ports))
        {
            options.HealthPorts.Add(int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                ? number
                : throw new InvalidOperationException($"{ports.Path} contains a value that is not a port number: {port}"));
        }

        var duration = section.GetSection(HealthCacheDurationKey);
        if (!string.IsNullOrWhiteSpace(duration.Value))
        {
            options.HealthCacheDuration = TimeSpan.TryParse(duration.Value, CultureInfo.InvariantCulture, out var time)
                ? time
                : throw new InvalidOperationException($"{duration.Path} must be a time span such as 00:00:05.");
        }

        var refusal = section.GetSection(RefusalWhileStoppingKey);
        if (!string.IsNullOrWhiteSpace(refusal.Value))
        {
            options.RefusalWhileStopping = Enum.TryParse<StoppingRefusal>(refusal.Value, ignoreCase: true, out var value) && Enum.IsDefined(value)
                ? value
                : throw new InvalidOperationException($"{refusal.Path} must be one of {string.Join(", ", Enum.GetNames<StoppingRefusal>())}.");
        }
    }

    private static IEnumerable<string> Values(IConfigurationSection section) =>
        section.GetChildren()
            .Select(static child => child.Value?.Trim())
            .OfType<string>()
            .Where(static value => value.Length > 0);
}
