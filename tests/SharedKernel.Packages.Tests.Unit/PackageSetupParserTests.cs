namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests the optional sections that prepare a host: sources, prerequisites, downloads, connections, and mise tools.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class PackageSetupParserTests
{
    private const string Digest = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789ABCDEF";

    private const string Source =
        $$"""{"name":"vendor","keyFile":"files/vendor.asc","keySha256":"{{Digest}}","uri":"https://packages.example.com/apt","suite":"stable","components":["main"]}""";

    private const string Remote = """{"name":"apps","url":"https://apps.example.com/repo/apps.flatpakrepo"}""";

    private const string Download =
        $$"""{"name":"tool","version":"1.2.3-1","architecture":"amd64","url":"https://example.com/tool%2B1.deb?raw=1","sha256":"{{Digest}}"}""";

    [Fact]
    public async Task Every_section_is_read()
    {
        // Arrange
        const string Sections = $$"""
            "sources":{"apt":[{{Source}}],"flatpak":[{{Remote}}]},"prerequisites":{"apt":["cargo","g++"]},"downloads":{"apt":[{{Download}}]},
            "snapConnections":[{"snap":"tool","plug":"hardware-observe"},{"snap":"tool","plug":"content","slot":"other:content"}],
            "mise":{"tools":[{"name":"node","version":"24"}]},"installation":{"searchPaths":[".cargo/bin"]}
            """;

        // Act
        var configuration = await SetupSections.Read(Sections);

        // Assert
        var setup = configuration.Setup;
        setup.AptSources.ShouldHaveSingleItem().SourceLine("ignored")
            .ShouldBe("deb [signed-by=/etc/apt/keyrings/vendor.asc] https://packages.example.com/apt stable main\n");
        setup.FlatpakRemotes.ShouldHaveSingleItem().Name.ShouldBe("apps");
        setup.AptPrerequisites.Select(static package => package.ToString()).ShouldBe(["cargo", "g++"]);
        setup.AptDownloads.ShouldHaveSingleItem().Url.ShouldBe("https://example.com/tool%2B1.deb?raw=1");
        setup.SnapConnections.Select(static connection => connection.PlugReference).ShouldBe(["tool:hardware-observe", "tool:content"]);
        setup.MiseTools.ShouldHaveSingleItem().Version.ShouldBe("24");
        configuration.Installation.SearchPaths.ShouldBe([".cargo/bin"]);
    }

    [Fact]
    public async Task Without_the_sections_nothing_is_declared()
    {
        // Act
        var configuration = await SetupSections.Read("\"minimumReleaseAgeDays\":7");

        // Assert
        configuration.Setup.AptSources.ShouldBeEmpty();
        configuration.Setup.MiseTools.ShouldBeEmpty();
        configuration.Installation.SearchPaths.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("\"name\":\"vendor\"", "\"name\":\"../vendor\"", "name")]
    [InlineData("\"name\":\"vendor\"", "\"name\":\"\"", "name")]
    [InlineData("files/vendor.asc", "../vendor.asc", "keyFile")]
    [InlineData("files/vendor.asc", "/etc/vendor.asc", "keyFile")]
    [InlineData("files/vendor.asc", "files/vendor.txt", "keyFile")]
    [InlineData(Digest, "0123", "keySha256")]
    [InlineData("https://packages", "http://packages", "uri")]
    [InlineData("https://packages", "https://user@packages", "uri")]
    [InlineData("example.com/apt", "example.com:8443/apt", "uri")]
    [InlineData("example.com/apt", "example.com/apt?x=1", "uri")]
    [InlineData("example.com/apt", "example.com/apt#x", "uri")]
    [InlineData("example.com/apt", "example.com/apt%0Adeb", "uri")]
    [InlineData("example.com/apt", "example.com/apt main ]", "uri")]
    [InlineData("https://packages.example.com/apt", "packages/apt", "uri")]
    [InlineData("\"suite\":\"stable\"", "\"suite\":\"{version}\"", "suite")]
    [InlineData("\"suite\":\"stable\"", "\"suite\":\"stable main\"", "suite")]
    [InlineData("[\"main\"]", "[]", "components")]
    [InlineData("[\"main\"]", "[\"main\\nother\"]", "components[0]")]
    [InlineData("[\"main\"]", "[\"main\",\"main\"]", "components[1]")]
    [InlineData("[\"main\"]", "[null]", "components[0]")]
    [InlineData("[\"main\"]", "[\"main\"],\"architectures\":[]", "architectures")]
    [InlineData("[\"main\"]", "[\"main\"],\"architectures\":[\"vax\"]", "architectures[0]")]
    public async Task An_invalid_apt_repository_is_refused_with_its_path(string valid, string invalid, string property)
    {
        // Arrange
        var source = Source.Replace(valid, invalid, StringComparison.Ordinal);

        // Act
        var message = await SetupSections.ReadInvalid($$"""{"apt":[{{source}}]}""", "sources");

        // Assert
        message.ShouldStartWith($".config/sharedkernel-packages.json: $.sources.apt[0].{property} ", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"name\":\"apps\"", "\"name\":\"--user\"", "name")]
    [InlineData("https:", "http:", "url")]
    [InlineData("apps.flatpakrepo", "apps", "url")]
    [InlineData("apps.flatpakrepo", "apps.flatpakrepo?x", "url")]
    [InlineData("apps.flatpakrepo\"", "apps.flatpakrepo\",\"sha256\":\"0123\"", "sha256")]
    [InlineData("apps.flatpakrepo\"", "apps.flatpakrepo\",\"repositoryUrl\":\"http://apps.example.com/repo\"", "repositoryUrl")]
    public async Task An_invalid_flatpak_remote_is_refused_with_its_path(string valid, string invalid, string property)
    {
        // Arrange
        var remote = Remote.Replace(valid, invalid, StringComparison.Ordinal);

        // Act
        var message = await SetupSections.ReadInvalid($$"""{"flatpak":[{{remote}}]}""", "sources");

        // Assert
        message.ShouldContain($"$.sources.flatpak[0].{property} ", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("HTTPS://apps.example.com/a.flatpakrepo")]
    [InlineData("Https://apps.example.com/a.flatpakrepo")]
    [InlineData(" https://apps.example.com/a.flatpakrepo")]
    [InlineData("https://apps.example.com/a.flatpakrepo ")]
    [InlineData("https://apps.example.com/\u00e4.flatpakrepo")]
    [InlineData("https://\u00e4pps.example.com/a.flatpakrepo")]
    [InlineData("https:\\\\\\\\apps.example.com/a.flatpakrepo")]
    [InlineData("https://apps.example.com\\\\repo/a.flatpakrepo")]
    [InlineData("https:/apps.example.com/a.flatpakrepo")]
    public async Task An_address_that_a_program_can_read_differently_is_refused_everywhere(string address)
    {
        // Arrange
        string[] sections =
        [
            $$""" "sources":{"apt":[{{Source.Replace("https://packages.example.com/apt", address, StringComparison.Ordinal)}}]}""",
            $$""" "sources":{"flatpak":[{{Remote.Replace("https://apps.example.com/repo/apps.flatpakrepo", address, StringComparison.Ordinal)}}]}""",
            $$""" "sources":{"flatpak":[{"name":"apps","url":"https://apps.example.com/a.flatpakrepo","repositoryUrl":"{{address}}"}]}""",
            $$""" "downloads":{"apt":[{{Download.Replace("https://example.com/tool%2B1.deb?raw=1", address, StringComparison.Ordinal)}}]}""",
        ];

        // Act
        var messages = await Task.WhenAll(sections.Select(SetupSections.ReadRefusal));

        // Assert
        messages.ShouldAllSatisfy(static message => message.ShouldNotBeNull().ShouldContain("must be an absolute https address", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_address_is_kept_in_its_normal_form()
    {
        // Arrange
        const string Sections = $$"""
            "sources":{"flatpak":[{"name":"apps","url":"https://Apps.Example.com/x/../repo/apps.flatpakrepo","repositoryUrl":"https://CDN.example.com/apps"}]},
            "downloads":{"apt":[{"name":"tool","version":"1.2.3-1","architecture":"amd64","url":"https://EXAMPLE.com/a/./tool.deb","sha256":"{{Digest}}"}]}
            """;

        // Act
        var configuration = await SetupSections.Read(Sections);

        // Assert
        var remote = configuration.Setup.FlatpakRemotes.ShouldHaveSingleItem();
        remote.Url.ShouldBe("https://apps.example.com/repo/apps.flatpakrepo");
        remote.RepositoryUrl.ShouldBe("https://cdn.example.com/apps");
        configuration.Setup.AptDownloads.ShouldHaveSingleItem().Url.ShouldBe("https://example.com/a/tool.deb");
    }

    [Theory]
    [InlineData("sources", """{"flatpak":[{"name":"NAME","url":"https://example.com/a.flatpakrepo"}]}""", 100, "$.sources.flatpak[0].name ")]
    [InlineData("snapConnections", """[{"snap":"NAME","plug":"network"}]""", 100, "$.snapConnections[0].snap ")]
    [InlineData("snapConnections", """[{"snap":"tool","plug":"NAME"}]""", 100, "$.snapConnections[0].plug ")]
    [InlineData("snapConnections", """[{"snap":"tool","plug":"network","slot":"other:NAME"}]""", 100, "$.snapConnections[0].slot ")]
    [InlineData("mise", """{"tools":[{"name":"NAME","version":"1"}]}""", 100, "$.mise.tools[0].name ")]
    [InlineData("mise", """{"tools":[{"name":"node","version":"1NAME"}]}""", 127, "$.mise.tools[0].version ")]
    [InlineData("powershellModules", """[{"name":"Example","minimumVersion":"1.0NAME","repository":"PSGallery"}]""", 125, "$.powershellModules[0].minimumVersion ")]
    [InlineData("brew", """{"forbidden":["NAME"]}""", 214, "$.brew.forbidden[0] ")]
    [InlineData("brew", """{"serviceOwner":"aNAME"}""", 63, "$.brew.serviceOwner ")]
    [InlineData("installation", """{"flatpakRemote":"NAME"}""", 100, "$.installation.flatpakRemote ")]
    [InlineData("sources", """{"flatpak":[{"name":"apps","url":"https://example.com/NAME.flatpakrepo"}]}""", 2016, "$.sources.flatpak[0].url ")]
    public async Task A_name_version_or_address_has_a_length_limit(string section, string content, int longest, string expected)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(content);
        var valid = $"\"{section}\":{content.Replace("NAME", new string('0', longest), StringComparison.Ordinal)}";
        var tooLong = $"\"{section}\":{content.Replace("NAME", new string('0', longest + 1), StringComparison.Ordinal)}";

        // Act
        var accepted = await SetupSections.ReadRefusal(valid);
        var refused = await SetupSections.ReadRefusal(tooLong);

        // Assert
        accepted.ShouldBeNull();
        refused.ShouldNotBeNull().ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"name\":\"tool\"", "\"name\":\"-tool\"", ".name ")]
    [InlineData("1.2.3-1", "latest", ".version ")]
    [InlineData("amd64", "any", ".architecture ")]
    [InlineData("https:", "http:", ".url ")]
    [InlineData("https://", "https://user:secret@", ".url ")]
    [InlineData(Digest, "xyz", ".sha256 ")]
    [InlineData("1.2.3-1", "1.2.4-1", " must match an entry tool=1.2.4-1 of $.packages.apt.")]
    public async Task An_invalid_download_is_refused_with_its_path(string valid, string invalid, string expected)
    {
        // Arrange
        var download = Download.Replace(valid, invalid, StringComparison.Ordinal);

        // Act
        var message = await SetupSections.ReadInvalid($$"""{"apt":[{{download}}]}""", "downloads");

        // Assert
        message.ShouldContain("$.downloads.apt[0]" + expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("prerequisites", """{"apt":["cargo=1.0"]}""", "$.prerequisites.apt[0] ")]
    [InlineData("prerequisites", """{"apt":["--purge"]}""", "$.prerequisites.apt[0] ")]
    [InlineData("prerequisites", """{"apt":["cargo-"]}""", "$.prerequisites.apt[0] ")]
    [InlineData("prerequisites", """{"apt":[null]}""", "$.prerequisites.apt[0] ")]
    [InlineData("prerequisites", """{"apt":["cargo","cargo"]}""", "$.prerequisites.apt[1] repeats cargo.")]
    [InlineData("snapConnections", """[{"snap":"--all","plug":"network"}]""", "$.snapConnections[0].snap ")]
    [InlineData("snapConnections", """[{"snap":"tool","plug":"tool:network"}]""", "$.snapConnections[0].plug ")]
    [InlineData("snapConnections", """[{"snap":"tool","plug":"network","slot":"network"}]""", "$.snapConnections[0].slot ")]
    [InlineData("snapConnections", """[null]""", "$.snapConnections[0] must not be null.")]
    [InlineData("mise", """{"tools":[{"name":"npm:tool","version":"1"}]}""", "$.mise.tools[0].name ")]
    [InlineData("mise", """{"tools":[{"name":"node","version":"latest"}]}""", "$.mise.tools[0].version ")]
    [InlineData("mise", """{"tools":[{"name":"node","version":"24 --force"}]}""", "$.mise.tools[0].version ")]
    [InlineData("mise", """{"tools":[{"name":"node","version":"24"},{"name":"node","version":"22"}]}""", "$.mise.tools[1] repeats node.")]
    [InlineData("installation", """{"searchPaths":["/usr/local/bin"]}""", "$.installation.searchPaths[0] ")]
    [InlineData("installation", """{"searchPaths":["../bin"]}""", "$.installation.searchPaths[0] ")]
    [InlineData("installation", """{"searchPaths":[".bin:/tmp"]}""", "$.installation.searchPaths[0] ")]
    [InlineData("installation", """{"searchPaths":[null]}""", "$.installation.searchPaths[0] ")]
    [InlineData("powershellModules", """[{"name":"Example*","minimumVersion":"1.0.0","repository":"PSGallery"}]""", "$.powershellModules[0].name ")]
    [InlineData("powershellModules", """[{"name":"Example","minimumVersion":"1","repository":"PSGallery"}]""", "$.powershellModules[0].minimumVersion ")]
    [InlineData("powershellModules", """[{"name":"Example","minimumVersion":"1.0.0-preview","repository":"PSGallery"}]""", "$.powershellModules[0].minimumVersion ")]
    [InlineData("powershellModules", """[{"name":"Example","minimumVersion":" 1.0.0","repository":"PSGallery"}]""", "$.powershellModules[0].minimumVersion ")]
    [InlineData("powershellModules", """[{"name":"Example","minimumVersion":"1.0.0","repository":"PS Gallery"}]""", "$.powershellModules[0].repository ")]
    [InlineData("powershellModules", """[{"name":"Example","minimumVersion":"1.0.0","repository":"PSGallery"},{"name":"EXAMPLE","minimumVersion":"1.0.0","repository":"PSGallery"}]""", "$.powershellModules[1] repeats EXAMPLE.")]
    [InlineData("powershellModules", "[null]", "$.powershellModules[0] must not be null.")]
    [InlineData("brew", """{"prefix":"homebrew"}""", "$.brew.prefix ")]
    [InlineData("brew", """{"prefix":"/opt/../srv"}""", "$.brew.prefix ")]
    [InlineData("brew", """{"prefix":"/opt/home brew"}""", "$.brew.prefix ")]
    [InlineData("brew", """{"prefix":"/"}""", "$.brew.prefix ")]
    [InlineData("brew", """{"casks":["example-app"]}""", "$.brew.casks[0] must be an entry of $.packages.brew.")]
    [InlineData("brew", """{"casks":["--force"]}""", "$.brew.casks[0] must be a Homebrew name.")]
    [InlineData("brew", """{"casks":[null]}""", "$.brew.casks[0] must not be null.")]
    [InlineData("brew", """{"forbidden":["user/tap/tool"]}""", "$.brew.forbidden[0] must be a Homebrew name.")]
    [InlineData("brew", """{"forbidden":["one","one"]}""", "$.brew.forbidden[1] repeats one.")]
    [InlineData("brew", """{"serviceOwner":""}""", "$.brew.serviceOwner must be an account name")]
    [InlineData("brew", """{"serviceOwner":"-n"}""", "$.brew.serviceOwner must be an account name")]
    [InlineData("brew", """{"serviceOwner":"#0"}""", "$.brew.serviceOwner must be an account name")]
    [InlineData("brew", """{"excludedOwner":"one two"}""", "$.brew.excludedOwner must be an account name")]
    [InlineData("brew", """{"serviceOwner":"one","excludedOwner":"two"}""", "$.brew.excludedOwner cannot be combined with $.brew.serviceOwner.")]
    [InlineData("brew", """{"serviceOwner":"one","allowSudo":true}""", "$.brew.allowSudo must be false")]
    public async Task An_invalid_entry_is_refused_with_its_path(string section, string content, string expected)
    {
        // Act
        var message = await SetupSections.ReadInvalid(content, section);

        // Assert
        message.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_repositories_cannot_share_a_name()
    {
        // Act
        var message = await SetupSections.ReadInvalid($$"""{"apt":[{{Source}},{{Source}}]}""", "sources");

        // Assert
        message.ShouldContain("$.sources.apt[1] repeats vendor.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("sources", """{"brew":[]}""")]
    [InlineData("sources", """{"apt":[{"name":"vendor"}]}""")]
    [InlineData("prerequisites", """{"snap":[]}""")]
    [InlineData("downloads", """{"apt":[],"apt":[]}""")]
    [InlineData("snapConnections", """[{"snap":"tool","plug":"network","force":true}]""")]
    [InlineData("mise", """{}""")]
    [InlineData("mise", """{"tools":null}""")]
    [InlineData("brew", """{"account":"other"}""")]
    [InlineData("powershellModules", """[{"name":"Example","minimumVersion":"1.0.0"}]""")]
    [InlineData("powershellModules", """[{"name":"Example","minimumVersion":"1.0.0","repository":"PSGallery","scope":"AllUsers"}]""")]
    [InlineData("brew", """{"allowSudo":"yes"}""")]
    public async Task An_unknown_repeated_or_missing_member_is_refused(string section, string content)
    {
        // Act
        var message = await SetupSections.ReadInvalid(content, section);

        // Assert
        message.ShouldContain("is not valid at", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Editing_the_packages_keeps_the_other_sections()
    {
        // Arrange
        using var repository = SetupSections.Repository($$""" "sources":{"apt":[{{Source}}]},"snapConnections":[{"snap":"tool","plug":"network"}]""");
        var edit = await PackageConfigurationEdit.Open(repository.Path, TestContext.Current.CancellationToken);

        // Act
        var replacement = edit.Prepare(PackageManagerKind.Snap, ["tool-two"]);

        // Assert
        await edit.Save(replacement.ShouldNotBeNull(), TestContext.Current.CancellationToken);
        var saved = await PackagesConfiguration.Read(repository.Path, TestContext.Current.CancellationToken);
        saved.Setup.AptSources.ShouldHaveSingleItem().KeyFile.ShouldBe("files/vendor.asc");
        saved.Setup.SnapConnections.ShouldHaveSingleItem().Slot.ShouldBeNull();
        saved.Packages.For(PackageManagerKind.Snap).ShouldHaveSingleItem();
    }
}
