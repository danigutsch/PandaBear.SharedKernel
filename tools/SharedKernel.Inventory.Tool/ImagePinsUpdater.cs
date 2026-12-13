namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Writes the digest that the registry serves for a reference that has none. It never moves a tag, and it refuses to overwrite a digest that is already set: a tag
/// re-pushed upstream is a drift that an operator has to look at, not a diff that appears under a routine command. Overwriting is the deliberate second step.
/// </summary>
internal sealed class ImagePinsUpdater(ImagesSite site, ImagePinsSection pins, RegistryClient registry, bool adoptDrift, SmokeReport report)
{
    /// <summary>Updates each file once, and then finds an image that is pinned to different digests.</summary>
    internal async Task Run(IReadOnlyList<ImageFile> files, CancellationToken ct)
    {
        if (files.All(static file => file.References.Count == 0))
        {
            await report.Add(SmokeVerdict.Unproven("no image reference was found in the declared sources, so nothing is proven")).ConfigureAwait(false);
            return;
        }

        var effective = new List<(ImageReference Reference, string Digest)>();
        foreach (var file in files)
        {
            effective.AddRange(await Update(file, ct).ConfigureAwait(false));
        }

        foreach (var conflict in ImageConflicts.Find(effective))
        {
            await report.Add(SmokeVerdict.Fail(conflict)).ConfigureAwait(false);
        }
    }

    private async Task<IReadOnlyList<(ImageReference Reference, string Digest)>> Update(ImageFile file, CancellationToken ct)
    {
        var edits = new List<(ImageReference Reference, string Digest)>();
        foreach (var reference in file.References)
        {
            if (await Decide(reference, ct).ConfigureAwait(false) is { } digest)
            {
                edits.Add((reference, digest));
            }
        }

        var written = true;
        if (edits.Count > 0)
        {
            try
            {
                await ImageRewrite.Publish(site.Directory, file, ImageRewrite.Apply(file.Text, edits), ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException)
            {
                written = false;
                await report.Add(SmokeVerdict.Fail($"WRITE {file.Path}: the file was not changed. {(ex is IOException ? ex.Message : "A symbolic link is not followed.")}")).ConfigureAwait(false);
            }
        }

        return file.References.Select(reference => (reference, written && edits.Find(edit => edit.Reference == reference) is { Digest: { } digest } ? digest : reference.Digest)).ToArray();
    }

    /// <summary>Returns the digest to write for the reference, or <see langword="null"/> when nothing is to be written.</summary>
    private async Task<string?> Decide(ImageReference reference, CancellationToken ct)
    {
        if (ImagePinRule.TagProblem(reference, pins.Exceptions) is { } tag)
        {
            await report.Add(SmokeVerdict.Fail($"REFUSED {reference.Where}: {tag}; a digest is not written beside a tag that is not an exact version")).ConfigureAwait(false);
            return null;
        }

        var answer = await registry.Digest(reference.Repository, reference.Tag, ct).ConfigureAwait(false);
        if (answer.Outcome != RegistryOutcome.Served)
        {
            await report.Add(ImagePinVerdicts.Unserved(reference, answer)).ConfigureAwait(false);
            return null;
        }

        if (answer.Detail == reference.Digest)
        {
            await report.Add(SmokeVerdict.Pass($"{reference.Where} serves the pinned digest")).ConfigureAwait(false);
            return null;
        }

        if (reference.Digest.Length > 0 && !adoptDrift)
        {
            await report.Add(ImagePinVerdicts.Drift(reference, answer.Detail)).ConfigureAwait(false);
            return null;
        }

        await report.Add(SmokeVerdict.Pass(reference.Digest.Length == 0
            ? $"PINNED {reference.Where} -> {answer.Detail}"
            : $"REPINNED {reference.Where}: {reference.Digest} -> {answer.Detail}")).ConfigureAwait(false);
        return answer.Detail;
    }
}
