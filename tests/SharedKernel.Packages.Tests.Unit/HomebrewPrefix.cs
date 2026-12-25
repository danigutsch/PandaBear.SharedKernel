using System.Runtime.Versioning;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>A Homebrew prefix in a temporary directory, whose <c>bin</c> holds executable files with the given names.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class HomebrewPrefix : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    /// <summary>Creates the prefix with <paramref name="programs"/>.</summary>
    public HomebrewPrefix(params string[] programs)
    {
        foreach (var program in programs)
        {
            FakeExecutable.WriteScript(Program(program), "exit 1\n");
        }
    }

    /// <summary>Gets the absolute path.</summary>
    public string Path => _directory.Path;

    /// <summary>Gets the <c>brew</c> section that declares this prefix.</summary>
    public string Section => $$""" "brew":{"prefix":"{{Path}}"}""";

    /// <summary>Returns the absolute path of a program of the prefix.</summary>
    public string Program(string name) => System.IO.Path.Combine(Path, "bin", name);

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
