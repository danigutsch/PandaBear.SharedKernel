using System.Text.RegularExpressions;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Judges one service of a standby stack: nothing is built on the host, the image is pinned to a tag or a digest and never floats, a stateful service has time to write
/// its data out on the way down and does not override its image's own stop signal, a PostgreSQL major matches its counterpart, and every mount satisfies the contract.
/// </summary>
internal static partial class ImageParityService
{
    // Services that hold data in memory and write it out on the way down. The engine default is ten seconds and then SIGKILL, which is fine for a reverse proxy and
    // wrong for a database: a killed cluster replays its log on the next start. Matched by the last path segment of the image, not by the service name and not by a
    // substring, because an exporter whose name contains "postgres" holds no data at all.
    private static readonly Dictionary<string, int> GraceFloors = new(StringComparer.OrdinalIgnoreCase) { ["postgres"] = 60, ["valkey"] = 20, ["redis"] = 20, ["mariadb"] = 60, ["mysql"] = 60 };

    /// <summary>Returns every way the service breaks the contract.</summary>
    /// <param name="stack">The stack directory name.</param>
    /// <param name="name">The service name.</param>
    /// <param name="service">The service mapping.</param>
    /// <param name="values">The documented example values of the stack.</param>
    /// <param name="section">The declared contract.</param>
    /// <param name="majors">The PostgreSQL major of each counterpart.</param>
    internal static List<ImageParityFinding> Check(string stack, string name, YamlValue service, IReadOnlyDictionary<string, string> values, ImageParitySection section, IReadOnlyDictionary<string, int> majors)
    {
        var findings = new List<ImageParityFinding>();
        if (service.Kind != YamlValueKind.Mapping)
        {
            findings.Add(new(stack, name, "service is not a mapping"));
            return findings;
        }

        void Fail(string error) => findings.Add(new(stack, name, error));
        if (ComposeYaml.Get(service, "build") is not null)
        {
            Fail("uses build:, which is not reproducible on a standby host");
        }

        if (ComposeYaml.Get(service, "image") is not { Kind: YamlValueKind.Scalar } image || ComposeYaml.IsNull(image))
        {
            Fail("service has no image");
        }
        else
        {
            Image(image.Text, service, stack, majors, section.Catalog?.StackSuffix, Fail);
        }

        Mounts(ComposeYaml.Get(service, "volumes"), values, section.DataRootVariable, Fail);
        return findings;
    }

    private static void Image(string image, YamlValue service, string stack, IReadOnlyDictionary<string, int> majors, string? suffix, Action<string> fail)
    {
        var (repository, tag, digest) = ImageName.SplitReference(image);
        if (tag.Length == 0 && digest.Length == 0)
        {
            fail($"image '{image}' has no tag");
        }
        else if (tag.Length > 0 && ImagePinRule.IsFloating(tag))
        {
            fail($"image tag '{tag}' floats");
        }

        var last = repository[(repository.LastIndexOf('/', StringComparison.Ordinal) + 1)..];
        if (GraceFloors.TryGetValue(last, out var floor))
        {
            Stateful(last, floor, service, fail);
        }

        if (Postgres().Match(image) is { Success: true } match && majors.TryGetValue(suffix is not null && stack.EndsWith(suffix, StringComparison.Ordinal) ? stack[..^suffix.Length] : stack, out var expected)
            && int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) is var major && major != expected)
        {
            fail($"postgres major {major} does not match the counterpart's {expected}; a restore or replica across majors will not work");
        }
    }

    private static void Stateful(string kind, int floor, YamlValue service, Action<string> fail)
    {
        var declared = ComposeYaml.Get(service, "stop_grace_period");
        if (ComposeYaml.IsNull(declared))
        {
            fail($"{kind} service declares no stop_grace_period, so it takes the engine default of 10s and then SIGKILL; want at least {floor}s");
        }
        else if (declared is not { Kind: YamlValueKind.Scalar } || ComposeDuration.Seconds(declared.Text) is not { } seconds)
        {
            fail($"stop_grace_period '{(declared!.Kind == YamlValueKind.Scalar ? declared.Text : "(not a scalar)")}' is not a duration compose can read");
        }
        else if (seconds < floor)
        {
            fail($"stop_grace_period '{declared.Text}' is below the {floor}s floor for a {kind} service");
        }

        if (ComposeYaml.Get(service, "stop_signal") is { } signal && !ComposeYaml.IsNull(signal))
        {
            fail($"declares stop_signal '{(signal.Kind == YamlValueKind.Scalar ? signal.Text : "(not a scalar)")}'; a {kind} image ships the STOPSIGNAL its own shutdown expects, and overriding it is strictly worse than saying nothing: "
                + "a signal that turns a fast shutdown into a smart one waits for clients to disconnect, and so runs the grace period out to SIGKILL under load");
        }
    }

    private static void Mounts(YamlValue? volumes, IReadOnlyDictionary<string, string> values, string dataRootVariable, Action<string> fail)
    {
        if (!ComposeYaml.IsSet(volumes))
        {
            return;
        }

        if (volumes!.Kind != YamlValueKind.Sequence)
        {
            fail("volumes is not a list");
            return;
        }

        foreach (var mount in volumes.Items)
        {
            if (mount.Kind != YamlValueKind.Scalar)
            {
                fail("non-string volume entry");
            }
            else if (ImageParityMount.Judge(mount.Text, values, dataRootVariable) is { } error)
            {
                fail(error);
            }
        }
    }

    [GeneratedRegex(@"postgres:(\d+)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Postgres();
}
