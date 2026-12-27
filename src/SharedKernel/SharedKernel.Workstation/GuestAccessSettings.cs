using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>Where the host keeps what it needs to log in to the guest.</summary>
/// <param name="Directory">The directory below the home directory, such as <c>~/.secrets/sandbox-vm</c>.</param>
internal sealed record GuestAccessSettings(string Directory)
{
    private const string Home = "~/";

    /// <summary>Gets why the settings are invalid, or <see langword="null"/>.</summary>
    public string? Problem => GuestForm.First(
        (Directory.StartsWith(Home, StringComparison.Ordinal) && DeclarationRules.IsRelativePath(Directory[Home.Length..]),
            "directory must be a directory below the home directory, such as ~/.secrets/sandbox-vm."));

    /// <summary>Returns the way to a file in the directory.</summary>
    /// <param name="home">The home directory.</param>
    /// <param name="name">The name of the file.</param>
    public HomeDescent Descent(string home, string name) =>
        new(HomeDescent.Normalize(home), RepositoryPath.Parse($"{Directory[Home.Length..]}/{name}"), AllowsGroupWrite: false);
}
