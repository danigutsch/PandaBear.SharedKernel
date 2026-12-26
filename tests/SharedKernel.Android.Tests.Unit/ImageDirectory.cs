using System.Text;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>A directory for the images of a list with two codes.</summary>
internal sealed class ImageDirectory : IDisposable
{
    private const string List = """{ "version": 1, "codes": [{ "name": "installer", "url": "https://phone.example.invalid/a?key=fixture" }, { "name": "list", "url": "https://phone.example.invalid/b" }] }""";

    private readonly TemporaryDirectory _files = new();

    /// <summary>Gets the directory, which does not exist at first.</summary>
    public string Path => System.IO.Path.Combine(_files.Path, "codes");

    /// <summary>Draws the images of the list.</summary>
    public async Task<IReadOnlyList<string>> Write(bool apply) => await QrCodeImages.Parse(Encoding.UTF8.GetBytes(List)).Write(Path, apply, TestContext.Current.CancellationToken);

    /// <inheritdoc />
    public void Dispose() => _files.Dispose();
}
