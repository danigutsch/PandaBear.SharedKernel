namespace SharedKernel.LoadTesting.Tests.Unit;

/// <summary>Named variations of <see cref="LoadTestSettings"/> that a test applies to the settings of a repository.</summary>
internal static class LoadTestSettingsExtensions
{
    /// <summary>Returns the settings with the generator arguments set.</summary>
    /// <param name="settings">The settings to start from.</param>
    /// <param name="arguments">The arguments that follow the generator command.</param>
    public static LoadTestSettings WithGeneratorArguments(this LoadTestSettings settings, params string[] arguments) => new()
    {
        Root = settings.Root,
        ConfigurationPath = settings.ConfigurationPath,
        Scenario = settings.Scenario,
        Environment = settings.Environment,
        GeneratorArguments = arguments,
    };

    /// <summary>Returns the settings that run the generator in a container of the given image.</summary>
    /// <param name="settings">The settings to start from.</param>
    /// <param name="image">The image reference.</param>
    public static LoadTestSettings InContainer(this LoadTestSettings settings, string image) => new()
    {
        Root = settings.Root,
        ConfigurationPath = settings.ConfigurationPath,
        Scenario = settings.Scenario,
        Environment = settings.Environment,
        Container = true,
        Image = image,
    };
}
