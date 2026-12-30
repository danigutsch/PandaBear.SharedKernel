using System.Text.Json;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests what the section of the scheduled task accepts.</summary>
[Trait(TestTraitNames.CapabilityName, "BackupsConfiguration")]
public sealed class WindowsTaskDeclarationTests : IDisposable
{
    private static readonly string Section = $$"""
        { "name": "Example backup", "source": "Example.Backup", "directory": "C:\\Tools\\Backup", "workerSha256": "{{new string('a', 64)}}", "resticSha256": "{{new string('b', 64)}}",
          "repository": "https://backup.example.invalid/laptop/files", "account": "laptop", "credentialFile": "C:\\Users\\example\\restic.env", "root": "C:\\Users\\example" }
        """;

    private readonly ConfigurationRepository _repository = new();

    [Fact]
    public async Task A_task_has_the_documented_defaults()
    {
        // Act
        var configuration = await _repository.Read($$"""{ "version": 1, "windowsTask": {{Section}} }""");

        // Assert
        configuration.WindowsTask.ShouldNotBeNull().StartTime.ShouldBe("12:00");
        configuration.WindowsTask.RandomDelayMinutes.ShouldBe(60);
        configuration.WindowsTask.KeptLogs.ShouldBeNull();
    }

    [Theory]
    [InlineData("name", "folder\\task")]
    [InlineData("name", " ")]
    [InlineData("source", "a\nb")]
    [InlineData("directory", "Tools")]
    [InlineData("directory", "\\\\server\\share")]
    [InlineData("directory", "C:\\Tools\\..\\Other")]
    [InlineData("directory", "C:\\Tools\"\\a")]
    [InlineData("workerSha256", "00")]
    [InlineData("resticSha256", "00")]
    [InlineData("repository", "http://backup.example.invalid/laptop/files")]
    [InlineData("repository", "https://user:word@backup.example.invalid/laptop/files")]
    [InlineData("repository", "https://backup.example.invalid/laptop")]
    [InlineData("account", "a b")]
    [InlineData("credentialFile", "restic.env")]
    [InlineData("credentialFile", "~other/restic.env")]
    [InlineData("credentialFile", "~/../other/restic.env")]
    [InlineData("root", "C:/Users/example")]
    [InlineData("root", "~/")]
    [InlineData("root", "~//notes")]
    [InlineData("root", "~\\a:b")]
    [InlineData("directory", "~\\Backup")]
    [InlineData("startTime", "24:00")]
    public async Task An_unsafe_value_is_refused_by_its_name(string property, string value)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(property);
        var section = System.Text.Json.Nodes.JsonNode.Parse(Section)!.AsObject();
        section[property] = value;
        Func<Task> read = async () => await _repository.Read($$"""{ "version": 1, "windowsTask": {{section.ToJsonString(JsonSerializerOptions.Web)}} }""");

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("$.windowsTask." + property, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("~", @"C:\Users\example")]
    [InlineData("~/notes/kept", @"C:\Users\example\notes\kept")]
    [InlineData(@"~\notes\kept", @"C:\Users\example\notes\kept")]
    [InlineData(@"~\notes/kept", @"C:\Users\example\notes\kept")]
    [InlineData(@"D:\Data", @"D:\Data")]
    public async Task A_path_below_the_profile_folder_becomes_absolute(string path, string expected)
    {
        // Arrange
        var configuration = await _repository.ReadTaskAt(Section, path);

        // Act
        var task = configuration.ResolveWindowsTask(@"C:\Users\example");

        // Assert
        task.Root.ShouldBe(expected);
        task.CredentialFile.ShouldBe(expected);
        configuration.WindowsTask.ShouldNotBeNull().Root.ShouldBe(path, "the configuration keeps what the file has, which does not depend on the account");
    }

    [Theory]
    [InlineData("/home/example")]
    [InlineData(@"\\server\profiles\example")]
    [InlineData("")]
    public async Task A_profile_folder_that_is_not_on_a_drive_is_refused(string home)
    {
        // Arrange
        var configuration = await _repository.ReadTaskAt(Section, "~/notes");
        Func<object> resolve = () => configuration.ResolveWindowsTask(home);

        // Act
        var exception = resolve.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("$.windowsTask.credentialFile starts with ~", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Absolute_paths_need_no_profile_folder()
    {
        // Arrange
        var configuration = await _repository.Read($$"""{ "version": 1, "windowsTask": {{Section}} }""");

        // Act
        var task = configuration.ResolveWindowsTask("/home/example");

        // Assert
        task.ShouldBe(configuration.WindowsTask);
    }

    [Theory]
    [InlineData("randomDelayMinutes", "1441")]
    [InlineData("excludes", "[\"\"]")]
    [InlineData("keptLogs", "0")]
    [InlineData("keptLogs", "1001")]
    public async Task A_value_out_of_range_is_refused_by_its_name(string property, string value)
    {
        // Arrange
        Func<Task> read = async () => await _repository.Read($$"""{ "version": 1, "windowsTask": {{Section.TrimEnd()[..^1]}}, "{{property}}": {{value}} } }""");

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("$.windowsTask." + property, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_vault_has_the_documented_defaults()
    {
        // Act
        var configuration = await _repository.Read($$"""
            { "version": 1, "windowsTask": {{Section.TrimEnd()[..^1]}},
              "vault": { "distribution": "Example Linux", "program": "~/bin/vault", "accountPasswordItem": "a b", "repositoryPasswordItem": "c" } } }
            """);

        // Assert
        configuration.WindowsTask.ShouldNotBeNull().Vault.ShouldBe(new WindowsVaultDeclaration("Example Linux", "~/bin/vault", "a b", "c", "password", "password"));
    }

    [Theory]
    [InlineData("distribution", "")]
    [InlineData("distribution", "-d")]
    [InlineData("distribution", "a/b")]
    [InlineData("program", "vault")]
    [InlineData("program", "~")]
    [InlineData("program", "/opt/")]
    [InlineData("program", "/opt/../vault")]
    [InlineData("program", "/opt/\"vault")]
    [InlineData("program", "/opt:/vault")]
    [InlineData("program", "/opt/a=b")]
    [InlineData("accountPasswordItem", " ")]
    [InlineData("accountPasswordItem", "a\nb")]
    [InlineData("repositoryPasswordItem", "a\"b")]
    [InlineData("repositoryPasswordItem", "a\\")]
    [InlineData("accountPasswordField", "--field")]
    [InlineData("repositoryPasswordField", "it's")]
    public async Task An_unsafe_value_of_the_vault_is_refused_by_its_name(string property, string value)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(property);
        var vault = System.Text.Json.Nodes.JsonNode.Parse("""{ "distribution": "Example", "program": "/opt/vault", "accountPasswordItem": "a", "repositoryPasswordItem": "b" }""")!.AsObject();
        vault[property] = value;
        Func<Task> read = async () => await _repository.Read($$"""{ "version": 1, "windowsTask": {{Section.TrimEnd()[..^1]}}, "vault": {{vault.ToJsonString(JsonSerializerOptions.Web)}} } }""");

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("$.windowsTask.vault." + property, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public void Dispose() => _repository.Dispose();
}
