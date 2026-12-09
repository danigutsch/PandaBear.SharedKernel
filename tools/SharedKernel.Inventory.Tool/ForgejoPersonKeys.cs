using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>The SSH public keys that one person has on the instance. Keys are public material and are declared inline.</summary>
/// <param name="Login">The account name; the person may not have an account yet.</param>
/// <param name="Keys">The public keys, one line each.</param>
internal sealed record ForgejoPersonKeys(string Login, IReadOnlyList<string> Keys)
{
    /// <summary>Reads the <c>keys</c> list of the <c>access</c> section.</summary>
    /// <exception cref="FormatException">An entry is incomplete, a key is not a public key line, or a person or key material repeats.</exception>
    internal static IReadOnlyList<ForgejoPersonKeys> Read(YamlValue node)
    {
        var people = new List<ForgejoPersonKeys>();
        foreach (var item in Items(node))
        {
            var fields = Fields(item, "login", "publicKeys");
            var keys = Items(fields["publicKeys"]).Select(static key => ForgejoKeyMaterial.Validate(Text(key))).ToArray();
            people.Add(new(ForgejoSite.Login(fields["login"]), keys));
        }

        var blobs = people.SelectMany(static person => person.Keys.Select(ForgejoKeyMaterial.Blob)).ToArray();
        if (people.Count == 0 || people.Any(static person => person.Keys.Count == 0)
            || people.Select(static person => person.Login).Distinct(StringComparer.OrdinalIgnoreCase).Count() != people.Count
            || blobs.Distinct(StringComparer.Ordinal).Count() != blobs.Length)
        {
            throw new FormatException("access.keys must list each person once, each with at least one key, and no key may be declared twice.");
        }

        return people;
    }
}
