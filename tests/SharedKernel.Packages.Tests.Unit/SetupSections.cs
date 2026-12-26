namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Reads configurations that add optional sections to one versioned apt package.</summary>
internal static class SetupSections
{
    /// <summary>Creates a repository whose configuration has <paramref name="sections"/>.</summary>
    public static ConfigurationRepository Repository(string sections) =>
        ConfigurationRepository.Create($$"""{"version":1,"packages":{"apt":["tool=1.2.3-1"]},{{sections}}}""");

    /// <summary>Reads a valid configuration with <paramref name="sections"/>.</summary>
    public static async Task<PackagesConfiguration> Read(string sections)
    {
        using var repository = Repository(sections);
        return await PackagesConfiguration.Read(repository.Path, TestContext.Current.CancellationToken);
    }

    /// <summary>Returns why a configuration with <paramref name="sections"/> is refused, or <see langword="null"/> when it is valid.</summary>
    public static async Task<string?> ReadRefusal(string sections)
    {
        try
        {
            await Read(sections);
            return null;
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }
    }

    /// <summary>Returns why a configuration with <paramref name="content"/> as its <paramref name="section"/> is refused.</summary>
    public static async Task<string> ReadInvalid(string content, string section)
    {
        Func<Task> read = async () => await Read($"\"{section}\":{content}");
        var exception = await read.ShouldThrow<InvalidOperationException>();
        return exception.Message;
    }
}
