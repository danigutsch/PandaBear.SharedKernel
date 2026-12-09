using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The service types that a site declares, and the statement that each one requires of a policy entry.</summary>
internal sealed class ServiceVocabulary
{
    private readonly SortedDictionary<string, ServiceRule> rules;

    private ServiceVocabulary(SortedDictionary<string, ServiceRule> rules) => this.rules = rules;

    /// <summary>Reads the <c>serviceTypes</c> mapping, whose values are <c>none</c>, <c>reason</c> or <c>published-or-reason</c>.</summary>
    /// <exception cref="FormatException">The mapping is empty or names an unknown rule.</exception>
    internal static ServiceVocabulary Read(JsonNode? node)
    {
        var declared = PolicyNodes.Object(node, "serviceTypes");
        var rules = new SortedDictionary<string, ServiceRule>(StringComparer.Ordinal);
        foreach (var (name, value) in declared)
        {
            rules.Add(name, PolicyNodes.Text(value) switch
            {
                "none" => ServiceRule.None,
                "reason" => ServiceRule.Reason,
                "published-or-reason" => ServiceRule.PublishedOrReason,
                _ => throw new FormatException("A service type rule must be none, reason or published-or-reason.")
            });
        }

        return rules.Count > 0 ? new(rules) : throw new FormatException("serviceTypes must declare at least one type.");
    }

    /// <summary>Returns why the entry does not state what its type requires, or <see langword="null"/> when it does.</summary>
    /// <remarks>An entry has to say what it is. A surface reached at an address rather than through the ingress says why, and a surface that is
    /// served at a name says which, so that a deliberate direct listener and one nobody has got to yet are not the same few lines.</remarks>
    internal string? Violation(JsonObject entry)
    {
        var type = PolicyNodes.Text(PolicyNodes.Get(entry, "type"));
        if (type is null || !rules.TryGetValue(type, out var rule))
        {
            return $"type must be one of [{string.Join(", ", rules.Keys)}]";
        }

        var reason = PolicyNodes.Stated(PolicyNodes.Get(entry, "reason"));
        return rule switch
        {
            ServiceRule.Reason when !reason => $"type: {type} needs a reason: why this surface is not reached through the ingress",
            ServiceRule.PublishedOrReason when !reason && !PolicyNodes.Stated(PolicyNodes.Get(entry, "publishedAs"))
                => $"type: {type} needs publishedAs (the name that serves it) or a reason why it is served at no name",
            _ => null
        };
    }
}
