using System.Reflection;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Reads the telemetry names that the SharedKernel libraries emit from their own telemetry constants.</summary>
internal static class EmittedTelemetryNames
{
    private static readonly string[] LibraryAssemblies =
    [
        "SharedKernel.AspNetCore",
        "SharedKernel.AspNetCore.Authentication",
        "SharedKernel.AspNetCore.RateLimiting",
        "SharedKernel.Blazor",
        "SharedKernel.EventSourcing",
        "SharedKernel.EventSourcing.Npgsql",
        "SharedKernel.MalwareScanning.ClamAv",
        "SharedKernel.Mediator.Abstractions",
        "SharedKernel.Observability.Npgsql",
        "SharedKernel.Scheduling",
    ];

    private const BindingFlags Declared = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>Gets the dotted instrument, span and attribute names declared by the telemetry types of the libraries.</summary>
    public static IReadOnlySet<string> Dotted { get; } = Read();

    /// <summary>Gets the same names as Prometheus spells them, with every dot replaced by an underscore.</summary>
    public static IReadOnlySet<string> Prometheus { get; } = Dotted.Select(name => name.Replace('.', '_')).ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> Read() =>
        LibraryAssemblies
            .SelectMany(name => Assembly.Load(name).GetTypes())
            .Where(IsTelemetryType)
            .SelectMany(Constants)
            .ToHashSet(StringComparer.Ordinal);

    private static bool IsTelemetryType(Type type) =>
        type.Name.Contains("Telemetry", StringComparison.Ordinal) || type.Name == "UiFailureReporter";

    private static IEnumerable<string> Constants(Type type)
    {
        var literals = type.GetFields(Declared)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string?)field.GetRawConstantValue());
        var properties = type.GetProperties(Declared)
            .Where(property => property.PropertyType == typeof(string) && property.GetIndexParameters().Length == 0 && property.GetMethod is not null)
            .Select(property => (string?)property.GetValue(null));
        return literals.Concat(properties).OfType<string>().Where(static value => value.Length > 0 && !value.Contains(' ', StringComparison.Ordinal));
    }
}
