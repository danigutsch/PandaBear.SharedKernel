namespace SharedKernel.Inventory.Tool;

/// <summary>The failures that a pin check and a pin update word the same way.</summary>
internal static class ImagePinVerdicts
{
    /// <summary>Words the failure of a registry that did not serve a digest.</summary>
    internal static SmokeVerdict Unserved(ImageReference reference, RegistryAnswer answer)
        => SmokeVerdict.Fail(answer.Outcome switch
        {
            RegistryOutcome.Gone => $"GONE {reference.Where}: registry answered {answer.Detail} for this tag",
            RegistryOutcome.Denied => $"DENIED {reference.Where}: registry answered {answer.Detail}; the anonymous reader may not see this repository, so nothing is proven about the tag",
            RegistryOutcome.Unreachable => $"UNREACHABLE {reference.Where}: {answer.Detail}",
            _ => $"UNUSABLE {reference.Where}: {answer.Detail}"
        });

    /// <summary>Words a digest that differs from the one that the registry serves.</summary>
    internal static SmokeVerdict Drift(ImageReference reference, string served)
        => SmokeVerdict.Fail($"DRIFT {reference.Where}: registry serves {served}, repo pins {reference.Digest}. Either the tag was re-pushed upstream, or the tag here was raised without clearing "
            + "the old digest; a digest records no tag it was read against, so the two cannot be told apart. The pinned bits are what runs until someone decides otherwise; adopt with `images pins update --adopt-drift`.");
}
