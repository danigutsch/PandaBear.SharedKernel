namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Builds the synthetic declarations and compose files that the image tests write. Hosts are <c>registry.example.test</c>.</summary>
internal static class ImagesDeclarations
{
    /// <summary>A value that sits in the <c>environment</c> of a compose file and must never reach a transcript.</summary>
    internal const string Secret = "s3cr3t-value-for-the-database";

    /// <summary>Returns a digest made of one repeated hexadecimal digit.</summary>
    internal static string Digest(char digit) => "sha256:" + new string(digit, 64);

    /// <summary>Declares pin sources, each one a block of <c>kind</c> lines already indented under <c>sources</c>, plus optional text under <c>pins</c>.</summary>
    internal static string Pins(string sources, string extra = "")
        => $"version: 1\npins:\n{extra}  sources:\n{sources}\n";

    /// <summary>Declares one compose file as a pin source.</summary>
    internal static string ComposeSource(string file) => $"    - kind: compose\n      file: {file}";

    /// <summary>Declares the published record.</summary>
    internal static string Published(string file) => $"version: 1\npublished:\n  file: {file}\n";

    /// <summary>Declares the parity contract over <c>compose</c>.</summary>
    internal static string Parity(string extra = "") => $"version: 1\nparity:\n  composeRoot: compose\n  dataRootVariable: DATA_ROOT\n  stopGraceSeconds: {{postgres: 60, valkey: 20, redis: 20, mariadb: 60, mysql: 60}}\n{extra}";

    /// <summary>Writes a compose file with one service per <c>name=image</c> pair, a comment, and a secret in the environment.</summary>
    internal static string Compose(params string[] services)
        => "# Why these images.\nservices:\n" + string.Concat(services.Select(static service =>
        {
            var (name, image) = (service[..service.IndexOf('=', StringComparison.Ordinal)], service[(service.IndexOf('=', StringComparison.Ordinal) + 1)..]);
            return $"  {name}:\n    image: {image}\n    environment:\n      DB_PASSWORD: {Secret}\n";
        }));

    /// <summary>The pinned reference of a synthetic image.</summary>
    internal static string Pinned(string name, string tag, char digit) => $"registry.example.test/team/{name}:{tag}@{Digest(digit)}";

    /// <summary>Returns a compose file with one service <c>web</c> and the given extra lines.</summary>
    internal static string Service(string body, string image = "registry.example.test/team/web:1.2.3") => $"services:\n  web:\n    image: {image}\n{body}";

    /// <summary>Returns a published-images record that holds one image.</summary>
    internal static string Record(string digest, string tag = "2026.08.12-a9b3100")
        => $"registry: registry.example.test/team\n\nimages:\n  - name: ci-shell\n    repository: registry.example.test/team/ci-shell\n    tag: \"{tag}\"\n    digest: {digest}\n    containerfile: tools/ci-shell/Containerfile\n    published: \"2026-08-12\"\n";
}
