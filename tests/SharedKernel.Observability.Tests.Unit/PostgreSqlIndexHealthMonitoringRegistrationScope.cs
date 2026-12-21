using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SharedKernel.Observability.Npgsql;

namespace SharedKernel.Observability.Tests.Unit;

/// <summary>Holds a service collection that tests register PostgreSQL index-health monitoring in and then inspect.</summary>
internal sealed class PostgreSqlIndexHealthMonitoringRegistrationScope
{
    private readonly ServiceCollection _services = [];

    private PostgreSqlIndexHealthMonitoringRegistrationScope()
    {
    }

    /// <summary>Gets the number of hosted service descriptors in the collection.</summary>
    public int HostedServiceCount => _services.Count(descriptor => descriptor.ServiceType == typeof(IHostedService));

    /// <summary>Gets the number of connection strings held by the single monitoring registration.</summary>
    public int RegisteredConnectionCount => GetRegistration().ConnectionStrings.Count;

    /// <summary>Gets the implementation type of the only registered hosted service; throws if there is not exactly one.</summary>
    public Type? HostedServiceImplementationType => _services
        .Single(descriptor => descriptor.ServiceType == typeof(IHostedService))
        .ImplementationType;

    /// <summary>Creates a scope whose service collection has no monitoring registered.</summary>
    public static PostgreSqlIndexHealthMonitoringRegistrationScope Empty()
    {
        return new PostgreSqlIndexHealthMonitoringRegistrationScope();
    }

    /// <summary>Creates a scope with monitoring already registered for the connection strings with default options.</summary>
    public static PostgreSqlIndexHealthMonitoringRegistrationScope Registered(IEnumerable<string> connectionStrings)
    {
        var scope = Empty();
        scope.Add(connectionStrings, new PostgreSqlIndexHealthMonitoringOptions());
        return scope;
    }

    /// <summary>Calls AddPostgreSqlIndexHealthMonitoring on the scope's service collection with default options.</summary>
    public void Add(IEnumerable<string> connectionStrings)
    {
        Add(connectionStrings, new PostgreSqlIndexHealthMonitoringOptions());
    }

    /// <summary>Calls AddPostgreSqlIndexHealthMonitoring on the scope's service collection, allowing repeated registration.</summary>
    public void Add(IEnumerable<string> connectionStrings, PostgreSqlIndexHealthMonitoringOptions options)
    {
        _services.AddPostgreSqlIndexHealthMonitoring(connectionStrings, options);
    }

    private PostgreSqlIndexHealthMonitoringRegistration GetRegistration()
    {
        var registration = _services
            .Single(descriptor => descriptor.ServiceType == typeof(PostgreSqlIndexHealthMonitoringRegistration))
            .ImplementationInstance as PostgreSqlIndexHealthMonitoringRegistration;

        return registration ?? throw new InvalidOperationException("PostgreSQL index-health monitoring registration is missing.");
    }
}
