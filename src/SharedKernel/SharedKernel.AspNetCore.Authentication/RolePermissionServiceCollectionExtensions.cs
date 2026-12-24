using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.Authentication;

/// <summary>Reads the role to permission map of an API boundary from the application configuration.</summary>
public static class RolePermissionServiceCollectionExtensions
{
    /// <summary>
    /// Returns the role to permission map that a configuration section holds, or <paramref name="defaults"/> when the section is absent, and
    /// validates a configured map when the host starts. Pass the result to <c>AddApiSecurity</c> or to an <see cref="ApiBearerScheme"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each child of the section is a role and holds the list of its permissions. A configured map replaces the default map as a whole. Role
    /// and permission names are compared ordinally. A role with an empty list holds no permission. The map is read once, when this method is called.
    /// </para>
    /// <para>
    /// The host fails to start with an <see cref="OptionsValidationException"/> that lists every problem of the map: a permission that the
    /// default map does not contain, a permission of the default map that no role holds, and a role that holds one text instead of a list.
    /// Call the method once per map; each map of a host is validated.
    /// </para>
    /// </remarks>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <param name="sectionName">The configuration section of the map, such as <c>Orders:RolePermissions</c>.</param>
    /// <param name="defaults">The default map. It must contain every permission that the application defines.</param>
    /// <returns>The permissions granted for each role.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/>, <paramref name="configuration"/>, <paramref name="sectionName"/> or <paramref name="defaults"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="sectionName"/> is empty or white-space.</exception>
    public static IReadOnlyDictionary<string, IReadOnlyCollection<string>> AddRolePermissions(
        this IServiceCollection services,
        IConfiguration configuration,
        string sectionName,
        IReadOnlyDictionary<string, IReadOnlyCollection<string>> defaults)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(sectionName);
        ArgumentNullException.ThrowIfNull(defaults);

        var section = configuration.GetSection(sectionName);
        if (!section.Exists())
        {
            return defaults;
        }

        var permissionsByRole = section.GetChildren().ToDictionary(static role => role.Key, ReadPermissions, StringComparer.Ordinal);
        var knownPermissions = defaults.Values.SelectMany(static permissions => permissions).ToHashSet(StringComparer.Ordinal);
        var validation = services.AddOptions<RolePermissionMapValidation>(sectionName).ValidateOnStart();
        foreach (var failure in FindFailures(section, permissionsByRole, knownPermissions))
        {
            validation.Validate(static _ => false, failure);
        }

        return permissionsByRole;
    }

    private static IReadOnlyCollection<string> ReadPermissions(IConfigurationSection role) =>
        [.. role.GetChildren().Select(static permission => permission.Value ?? string.Empty)];

    private static IEnumerable<string> FindFailures(
        IConfigurationSection section,
        Dictionary<string, IReadOnlyCollection<string>> permissionsByRole,
        HashSet<string> knownPermissions) =>
    [
        .. section.GetChildren()
            .Where(static role => !string.IsNullOrEmpty(role.Value))
            .Select(static role => $"{role.Path} holds one text instead of a list. Write each permission as an entry, such as {role.Path}:0."),
        .. permissionsByRole.SelectMany(role => role.Value
            .Except(knownPermissions, StringComparer.Ordinal)
            .Select(permission => $"{section.Path}:{role.Key} grants the unknown permission '{permission}'.")),
        .. knownPermissions
            .Except(permissionsByRole.Values.SelectMany(static permissions => permissions), StringComparer.Ordinal)
            .Select(permission => $"{section.Path} grants '{permission}' to no role.")
    ];
}
