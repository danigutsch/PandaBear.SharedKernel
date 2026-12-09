using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>The declared Actions runner registrations of a Forgejo instance, and the host names that a registration must never be minted from.</summary>
/// <param name="RefusedHosts">Host names, without domain, that run the daemon; minting from one would disconnect the job that asks for it.</param>
/// <param name="Registrations">The declared registrations, each owner and name once.</param>
internal sealed record ForgejoRunnersDeclaration(IReadOnlyList<string> RefusedHosts, IReadOnlyList<ForgejoRunnerRegistration> Registrations)
{
    /// <summary>Reads the <c>runners</c> section.</summary>
    /// <exception cref="FormatException">The section is incomplete, ambiguous or contains an unknown or unsupported value.</exception>
    internal static ForgejoRunnersDeclaration Read(YamlValue node)
    {
        var section = Fields(node, ["registrations"], ["refuseOnHosts"]);
        var hosts = section.TryGetValue("refuseOnHosts", out var list) ? Items(list).Select(static item => ForgejoSite.Login(item)).ToArray() : [];
        var registrations = Items(section["registrations"]).Select(Registration).ToArray();
        if (registrations.Length == 0 || registrations.Select(static entry => entry.Display).Distinct(StringComparer.OrdinalIgnoreCase).Count() != registrations.Length
            || hosts.Distinct(StringComparer.OrdinalIgnoreCase).Count() != hosts.Length)
        {
            throw new FormatException("runners.registrations must list at least one registration, and no owner and name pair or host may appear twice.");
        }

        return new(hosts, registrations);
    }

    private static ForgejoRunnerRegistration Registration(YamlValue node)
    {
        var fields = Fields(node, ["owner", "name"], ["kind", "labels", "serves"]);
        var kind = fields.TryGetValue("kind", out var value) ? Text(value) : "organization";
        var labels = fields.TryGetValue("labels", out var declared) ? Items(declared).Select(static item => ForgejoSite.Bounded(item, "A runner label is invalid.")).ToArray() : [];
        var serves = fields.TryGetValue("serves", out var repositories) ? Items(repositories).Select(static item => ForgejoSite.RepositoryName(item)).ToArray() : [];
        if (kind is not ("organization" or "user"))
        {
            throw new FormatException("A registration kind must be organization or user.");
        }

        if (labels.Distinct(StringComparer.Ordinal).Count() != labels.Length || serves.Distinct(StringComparer.OrdinalIgnoreCase).Count() != serves.Length)
        {
            throw new FormatException("A label or a served repository is listed twice.");
        }

        return new(ForgejoSite.Login(fields["owner"]), ForgejoSite.Bounded(fields["name"], "A runner name is invalid."), kind == "user", labels, serves);
    }
}
