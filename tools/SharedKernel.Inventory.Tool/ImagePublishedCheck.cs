using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Re-reads the registry for every image that a record file says was published. A registry without immutable tags can replace what a tag serves without a word, so the
/// record is a claim about a remote system that nothing else re-checks, and a stale claim is worse than none because a digest written down reads as proof.
/// </summary>
internal sealed class ImagePublishedCheck(string directory, string file, RegistryClient registry, SmokeReport report)
{
    /// <summary>Prints one verdict per recorded image. A record that holds no image is a failure.</summary>
    internal async Task Run(CancellationToken ct)
    {
        IReadOnlyList<(string Repository, string Tag, string Digest)> entries;
        try
        {
            entries = Read(await EndpointFiles.ReadText(directory, file, ct).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is IOException or FormatException)
        {
            await report.Add(SmokeVerdict.Unproven($"{file}: the record cannot be read. {ex.Message}")).ConfigureAwait(false);
            return;
        }

        foreach (var (repository, tag, digest) in entries)
        {
            await report.Add(await Judge(repository, tag, digest, ct).ConfigureAwait(false)).ConfigureAwait(false);
        }
    }

    private async Task<SmokeVerdict> Judge(string repository, string tag, string digest, CancellationToken ct)
    {
        var name = $"{repository}:{tag}";
        var answer = await registry.Digest(repository, tag, ct).ConfigureAwait(false);
        return answer.Outcome switch
        {
            RegistryOutcome.Gone => SmokeVerdict.Fail($"GONE {name}: registry answered {answer.Detail}. The recorded digest {digest} is no longer reachable under this tag, so a job that pulls it fails at container creation."),
            RegistryOutcome.Denied => SmokeVerdict.Unproven($"DENIED {name}: registry answered {answer.Detail}; the anonymous reader may not see this repository, so the recorded digest {digest} is neither confirmed nor refuted."),
            RegistryOutcome.Unreachable => SmokeVerdict.Unproven($"UNREACHABLE {name}: {answer.Detail}"),
            RegistryOutcome.Unusable => SmokeVerdict.Unproven($"UNUSABLE {name}: {answer.Detail}"),
            _ when answer.Detail == digest => SmokeVerdict.Pass(name),
            _ => SmokeVerdict.Fail($"DRIFT {name}: registry serves {answer.Detail}, {Path.GetFileName(file)} records {digest}. Either the tag was re-pushed, which a registry without immutable tags allows and which "
                + "freezes any machine that already pulled the old build, or the record was edited by hand. Do not fix the file until you know which.")
        };
    }

    private static List<(string Repository, string Tag, string Digest)> Read(string text)
    {
        var images = ComposeYaml.Get(ComposeYaml.Parse(text), "images");
        if (images is not { Kind: YamlValueKind.Sequence } || images.Items.Count == 0)
        {
            throw new FormatException("The record holds no images.");
        }

        return images.Items.Select(static entry => ComposeYaml.Get(entry, "repository") is { Kind: YamlValueKind.Scalar } repository && ComposeYaml.Get(entry, "tag") is { Kind: YamlValueKind.Scalar } tag
            && ComposeYaml.Get(entry, "digest") is { Kind: YamlValueKind.Scalar } digest && !ComposeYaml.IsNull(repository) && !ComposeYaml.IsNull(tag)
                ? (repository.Text, tag.Text, digest.Text)
                : throw new FormatException("Every recorded image needs a repository, a tag and a digest.")).ToList();
    }
}
