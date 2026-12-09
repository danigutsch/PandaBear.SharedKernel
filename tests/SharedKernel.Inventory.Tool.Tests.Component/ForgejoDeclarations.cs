using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Builds variants of the synthetic Forgejo declaration for the key and audit commands.</summary>
internal static class ForgejoDeclarations
{
    /// <summary>Appends an <c>access.keys</c> list that declares the given keys for each login.</summary>
    internal static string WithKeys(params (string Login, string[] Keys)[] people)
    {
        var text = new StringBuilder(ForgejoFixture.Declaration).Append("\n  keys:\n");
        foreach (var (login, keys) in people)
        {
            text.Append("    - login: ").Append(login).Append("\n      publicKeys:\n");
            foreach (var key in keys)
            {
                text.Append("        - \"").Append(key).Append("\"\n");
            }
        }

        return text.ToString();
    }

    /// <summary>Adds a <c>knownOverrides</c> list to the protection section; <paramref name="entries"/> are list items indented by four spaces.</summary>
    internal static string WithKnownOverrides(string entries)
        => ForgejoFixture.Declaration.Replace("access:\n", "  knownOverrides:\n" + entries + "access:\n", StringComparison.Ordinal);

    /// <summary>Returns a known override list item for a pull request of <c>acme/widgets</c>.</summary>
    internal static string Override(int pull, string? reason = "runner was down; every check passed afterwards")
        => $"    - repo: acme/widgets\n      pull: {pull}\n" + (reason is null ? string.Empty : $"      reason: {reason}\n");

    /// <summary>The runners section of the synthetic declaration: an organization runner and a user runner, and a host that must never mint.</summary>
    internal const string Runners = """

        runners:
          refuseOnHosts:
            - runner-host
          registrations:
            - owner: acme
              name: ci
              labels:
                - docker
              serves:
                - acme/widgets
            - owner: dave
              name: personal
              kind: user
              labels:
                - docker
              serves:
                - dave/notes
        """;

    /// <summary>Appends <paramref name="section"/> to the synthetic declaration, which is the runners section unless another one is given.</summary>
    internal static string WithRunners(string? section = null) => ForgejoFixture.Declaration + (section ?? Runners);
}
