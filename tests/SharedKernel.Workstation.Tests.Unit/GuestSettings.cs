using System.Text.Json.Nodes;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>The settings of a synthetic guest and the files that they name.</summary>
internal static class GuestSettings
{
    /// <summary>The content of the included file.</summary>
    public const string Vendor = "first line\n\nlast line\n";

    /// <summary>The cloud-init template.</summary>
    public const string CloudInit = """
        #cloud-config
        users: [{{guestUser}}]
        key: {{sshKey}}
        proxy: {{proxyUrl}}
        domains: {{allowedDomainsJson}}
        mount: {{persistentMount}}
        vendor: |
        {{vendorKey}}

        """;

    /// <summary>The section with every part.</summary>
    public const string Section = """
        {
          "provider": "incus",
          "name": "sandbox",
          "cpus": 4,
          "memory": "8GiB",
          "storage": {
            "rootSize": "40GiB",
            "persistentMount": "/persist",
            "volume": { "volumeGroup": "vg0", "logicalVolume": "sandbox", "size": "100GiB", "mapper": "sandbox-vm", "keyFile": "/etc/sandbox-vm/luks.key" }
          },
          "network": { "bridge": "sandboxbr0", "address": "172.30.5.1/24" },
          "proxy": {
            "port": 3128,
            "allowedDomains": ["packages.example.org"],
            "domainFiles": [{ "file": "files/policy.json", "member": "allowedDomains" }]
          },
          "guest": {
            "user": "worker",
            "cloudInit": "files/cloud-init.yaml",
            "includes": [{ "variable": "vendorKey", "source": "files/vendor.asc", "sha256": "SHA256", "indent": 2 }]
          },
          "access": { "directory": "~/.secrets/sandbox-vm" },
          "token": { "repositories": ["example-repo"], "permissions": { "contents": "write", "metadata": "read" }, "guestFile": "/persist/worker/token" },
          "incus": { "image": "images:debian/13/cloud", "pool": "sandbox", "acl": "sandbox" }
        }
        """;

    /// <summary>Returns the section with one value replaced, or removed without <paramref name="json"/>.</summary>
    /// <param name="path">The properties and indexes on the way, with dots between them.</param>
    /// <param name="json">The new value as JSON.</param>
    public static string With(string path, string? json)
    {
        var root = JsonNode.Parse(Section.Replace("SHA256", TestBytes.Sha256(Vendor), StringComparison.Ordinal))!;
        if (path.Length == 0)
        {
            return root.ToJsonString();
        }

        var names = path.Split('.');
        var parent = names[..^1].Aggregate(root, static (node, name) => int.TryParse(name, out var index) ? node[index]! : node[name]!);
        if (json is null)
        {
            parent.AsObject().Remove(names[^1]);
        }
        else if (int.TryParse(names[^1], out var last))
        {
            parent[last] = JsonNode.Parse(json);
        }
        else
        {
            parent[names[^1]] = JsonNode.Parse(json);
        }

        return root.ToJsonString();
    }

    /// <summary>Returns the workstation configuration that has a section.</summary>
    public static string Configuration(string section) => $$"""{ "version": 1, "guestVm": {{section}} }""";
}
