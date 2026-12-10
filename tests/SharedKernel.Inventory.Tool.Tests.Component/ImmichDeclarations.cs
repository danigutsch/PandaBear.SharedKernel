namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Derives declarations from the default one by replacing one piece of it, so that each test shows the single difference.</summary>
internal static class ImmichDeclarations
{
    /// <summary>Replaces exactly one occurrence, failing the test when the piece is not there.</summary>
    internal static string Replace(string from, string to)
    {
        ImmichFixture.Declaration.ShouldContain(from, StringComparison.Ordinal);
        return ImmichFixture.Declaration.Replace(from, to, StringComparison.Ordinal);
    }

    /// <summary>Gets the declaration without its settings.</summary>
    internal static string WithoutSettings => ImmichFixture.Declaration[..ImmichFixture.Declaration.IndexOf("settings:", StringComparison.Ordinal)]
        + ImmichFixture.Declaration[ImmichFixture.Declaration.IndexOf("photos:", StringComparison.Ordinal)..];

    /// <summary>Gets the declaration without its photos section.</summary>
    internal static string WithoutPhotos => ImmichFixture.Declaration[..ImmichFixture.Declaration.IndexOf("photos:", StringComparison.Ordinal)];

    /// <summary>Gets the declaration without its admin section and settings.</summary>
    internal static string PhotosOnly => "version: 1\nserver: https://photos.example.test\n" + ImmichFixture.Declaration[ImmichFixture.Declaration.IndexOf("photos:", StringComparison.Ordinal)..];
}
