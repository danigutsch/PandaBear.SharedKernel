namespace SharedKernel.Inventory.Tool;

/// <summary>Judges every reference of the declared sources against the pin rule and, unless it is offline, against what the registry serves; then finds an image that is pinned to two digests.</summary>
internal sealed class ImagePinsVerifier(ImagePinsSection pins, RegistryClient? registry, SmokeReport report)
{
    /// <summary>Prints one verdict per reference, then one per conflict. A walk that found no reference at all is a failure.</summary>
    internal async Task Run(IReadOnlyList<ImageFile> files, CancellationToken ct)
    {
        var references = files.SelectMany(static file => file.References).ToArray();
        if (references.Length == 0)
        {
            await report.Add(SmokeVerdict.Unproven("no image reference was found in the declared sources, so nothing is proven")).ConfigureAwait(false);
            return;
        }

        foreach (var reference in references)
        {
            await report.Add(await Judge(reference, ct).ConfigureAwait(false)).ConfigureAwait(false);
        }

        foreach (var conflict in ImageConflicts.Find(references.Select(static reference => (reference, reference.Digest))))
        {
            await report.Add(SmokeVerdict.Fail(conflict)).ConfigureAwait(false);
        }
    }

    private async Task<SmokeVerdict> Judge(ImageReference reference, CancellationToken ct)
    {
        if (ImagePinRule.TagProblem(reference, pins.Exceptions) is { } tag)
        {
            return SmokeVerdict.Fail($"TAG {reference.Where}: {tag}");
        }

        if (registry is null)
        {
            return ImagePinRule.DigestProblem(reference.Digest) is { } digest
                ? SmokeVerdict.Fail($"UNPINNED {reference.Where}: {digest}")
                : SmokeVerdict.Pass($"{reference.Where} is pinned (the registry was not asked)");
        }

        var answer = await registry.Digest(reference.Repository, reference.Tag, ct).ConfigureAwait(false);
        return answer.Outcome != RegistryOutcome.Served ? ImagePinVerdicts.Unserved(reference, answer)
            : answer.Detail == reference.Digest ? SmokeVerdict.Pass($"{reference.Where} serves the pinned digest")
            : reference.Digest.Length == 0 ? SmokeVerdict.Fail($"UNPINNED {reference.Where}: registry serves {answer.Detail}")
            : ImagePinVerdicts.Drift(reference, answer.Detail);
    }
}
