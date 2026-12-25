using SharedKernel.Results;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests reading and validating <c>.config/sharedkernel-externals.json</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class ExternalsConfigurationTests
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("""{"version":1}""")]
    [InlineData("""{"version":1,"archives":[],"executables":[]}""")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE}],"executables":[{EXECUTABLE}]}""")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"stripComponents":2,"format":"tar.bz2","localSource":"files/a.tar.bz2","ignoredFiles":["logs/log.txt"],"platform":"osx-arm64"}]}""")]
    [InlineData("""{"version":1,"executables":[{EXECUTABLE,"format":"zip","member":"dir/tool","platform":"win-x64"}]}""")]
    [InlineData("""{"version":1,"executables":[{EXECUTABLE,"format":"tar.gz","member":"./tool"}]}""")]
    [InlineData("""{"version":1,"executables":[{EXECUTABLE,"format":"zip","member":"/a\\b: c"}]}""")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"platform":"linux-x64"}],"executables":[{EXECUTABLE,"target":"share/tool","platform":"osx-arm64"}]}""")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"platform":"linux-x64"}],"executables":[{EXECUTABLE,"target":"share/tool/run","platform":"osx-arm64"}]}""")]
    [InlineData("""{"version":1,"archives":[{"target":"share/tool","url":"https://assets.test/a","sha256":"DIGEST","treeSha256":"DIGEST"},{"target":"share/tool-2","url":"https://assets.test/a","sha256":"DIGEST","treeSha256":"DIGEST"}]}""")]
    public async Task A_valid_configuration_is_accepted(string json)
    {
        // Arrange
        using var repository = ExternalsDeclaration.Repository(json);

        // Act
        var result = await ExternalsConfiguration.Read(repository.Path, Cancel);

        // Assert
        result.ShouldBeSuccess();
    }

    [Theory]
    [InlineData("""{"version":2}""", "$.version must be 1.")]
    [InlineData("""{"version":1,"archives":[null]}""", "$.archives[0] must be an object, not null.")]
    [InlineData("""{"version":1,"executables":[null]}""", "$.executables[0] must be an object, not null.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"target":"../share"}]}""", "$.archives[0].target must be a relative path")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"url":"http://assets.test/a"}]}""", "$.archives[0] (share/tool): url must be an absolute https address without user information.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"url":"https://user:secret@assets.test/a"}]}""", "$.archives[0] (share/tool): url must be an absolute https address without user information.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"url":"files/a"}]}""", "$.archives[0] (share/tool): url must be an absolute https address without user information.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"sha256":"abc"}]}""", "$.archives[0] (share/tool): sha256 must be 64 hexadecimal digits.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"treeSha256":"g"}]}""", "$.archives[0] (share/tool): treeSha256 must be 64 hexadecimal digits.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"stripComponents":3}]}""", "$.archives[0] (share/tool): stripComponents must be from 0 to 2.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"stripComponents":-1}]}""", "$.archives[0] (share/tool): stripComponents must be from 0 to 2.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"format":"zip"}]}""", "$.archives[0] (share/tool): format must be one of tar, tar.gz, tar.xz, tar.bz2.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"localSource":"/etc/a"}]}""", "$.archives[0] (share/tool): localSource must be a relative path")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"ignoredFiles":["a","../b"]}]}""", "$.archives[0] (share/tool): ignoredFiles[1] must be a relative path")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"ignoredFiles":[null]}]}""", "$.archives[0] (share/tool): ignoredFiles[0] must be a relative path")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"platform":"linux"}]}""", "$.archives[0] (share/tool): platform must be one of linux-x64, linux-arm64, osx-x64, osx-arm64, win-x64, win-arm64.")]
    [InlineData("""{"version":1,"executables":[{EXECUTABLE,"installedSha256":""}]}""", "$.executables[0] (bin/tool): installedSha256 must be 64 hexadecimal digits.")]
    [InlineData("""{"version":1,"executables":[{EXECUTABLE,"format":"tar.xz"}]}""", "$.executables[0] (bin/tool): format must be one of raw, bz2, tar.gz, zip.")]
    [InlineData("""{"version":1,"executables":[{EXECUTABLE,"member":"tool"}]}""", "$.executables[0] (bin/tool): member is allowed only for tar.gz and zip.")]
    [InlineData("""{"version":1,"executables":[{EXECUTABLE,"format":"bz2","member":"tool"}]}""", "$.executables[0] (bin/tool): member is allowed only for tar.gz and zip.")]
    [InlineData("""{"version":1,"executables":[{EXECUTABLE,"format":"zip"}]}""", "$.executables[0] (bin/tool): member must be the name of an archive entry without control characters.")]
    [InlineData("""{"version":1,"executables":[{EXECUTABLE,"format":"tar.gz","member":""}]}""", "$.executables[0] (bin/tool): member must be the name of an archive entry without control characters.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE}],"executables":[{EXECUTABLE,"target":"share/tool"}]}""", "$.executables[0] (share/tool): the target is declared more than once.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE}],"executables":[{EXECUTABLE,"target":"share/tool/bin/run"}]}""", "$.executables[0] (share/tool/bin/run): the target is inside the target share/tool.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE}],"executables":[{EXECUTABLE,"target":"share"}]}""", "$.archives[0] (share/tool): the target is inside the target share.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"platform":"linux-x64"}],"executables":[{EXECUTABLE,"target":"share/tool","platform":"linux-x64"}]}""", "$.executables[0] (share/tool): the target is declared more than once.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"platform":"linux-x64"}],"executables":[{EXECUTABLE,"target":"share/tool"}]}""", "$.executables[0] (share/tool): the target is declared more than once.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE}],"executables":[{EXECUTABLE,"target":"share/tool/run","platform":"osx-x64"}]}""", "$.executables[0] (share/tool/run): the target is inside the target share/tool.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"target":"share/\u0000"}]}""", "$.archives[0].target must not contain control characters.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"url":"https://assets.test/a\u0000"}]}""", "$.archives[0] (share/tool): url must not contain control characters.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"url":"\nhttps://assets.test/a"}]}""", "$.archives[0] (share/tool): url must not contain control characters.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"localSource":"files/\u001ba"}]}""", "$.archives[0] (share/tool): localSource must not contain control characters.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"ignoredFiles":["a","b\u007f"]}]}""", "$.archives[0] (share/tool): ignoredFiles[1] must not contain control characters.")]
    [InlineData("""{"version":1,"executables":[{EXECUTABLE,"format":"zip","member":"tool\u0000"}]}""", "$.executables[0] (bin/tool): member must be the name of an archive entry without control characters.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"acceptedTreeSha256":["1111111111111111111111111111111111111111111111111111111111111111","abc"]}]}""", "$.archives[0] (share/tool): acceptedTreeSha256[1] must be 64 hexadecimal digits.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"acceptedTreeSha256":[null]}]}""", "$.archives[0] (share/tool): acceptedTreeSha256[0] must be 64 hexadecimal digits.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"acceptedTreeSha256":["aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"]}]}""", "$.archives[0] (share/tool): acceptedTreeSha256[1] is listed more than once.")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"acceptedTreeSha256":["0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"]}]}""", "$.archives[0] (share/tool): acceptedTreeSha256[0] must differ from treeSha256.")]
    public async Task An_invalid_configuration_names_the_file_and_the_target(string json, string expected)
    {
        // Arrange
        using var repository = ExternalsDeclaration.Repository(json);

        // Act
        var result = await ExternalsConfiguration.Read(repository.Path, Cancel);

        // Assert
        var error = result.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        error.Detail.ShouldStartWith(".config/sharedkernel-externals.json: " + expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"version":1,"archive":[]}""")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"exact":true}]}""")]
    [InlineData("""{"version":1,"executables":[{EXECUTABLE,"localSource":"tool"}]}""")]
    [InlineData("""{"version":1,"archives":[{"target":"share/tool"}]}""")]
    [InlineData("""{"version":1,"executables":[{"target":"bin/tool","url":"https://assets.test/b","sha256":"DIGEST","installedSha256":"DIGEST"}]}""")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"acceptedTreeSha256":"DIGEST"}]}""")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"acceptedTreeSha256":[1]}]}""")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"acceptedTreeSHA256":[]}]}""")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"acceptedTreeSha256":[],"acceptedTreeSha256":[]}]}""")]
    [InlineData("""{"version":1,"executables":[{EXECUTABLE,"acceptedTreeSha256":[]}]}""")]
    [InlineData("""{"version":1,"version":1}""")]
    [InlineData("""{"version":1,"archives":[{ARCHIVE,"platform":"linux-x64","platform":"osx-x64"}]}""")]
    [InlineData("""{"version":1,/* note */"archives":[]}""")]
    [InlineData("""{"version":1,"archives":[],}""")]
    [InlineData("""{}""")]
    [InlineData("""[]""")]
    public async Task A_file_that_is_not_strict_or_has_unknown_or_missing_properties_is_invalid(string json)
    {
        // Arrange
        using var repository = ExternalsDeclaration.Repository(json);

        // Act
        var result = await ExternalsConfiguration.Read(repository.Path, Cancel);

        // Assert
        var error = result.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        error.Detail.ShouldStartWith(".config/sharedkernel-externals.json is not valid at $", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_file_is_invalid()
    {
        // Arrange
        using var repository = new TemporaryDirectory();

        // Act
        var result = await ExternalsConfiguration.Read(repository.Path, Cancel);

        // Assert
        var error = result.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        error.Detail.ShouldBe(".config/sharedkernel-externals.json does not exist.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public async Task One_to_eight_accepted_tree_digests_are_accepted(int count)
    {
        // Arrange
        using var repository = ExternalsDeclaration.Repository(ExternalsDeclaration.WithAcceptedTrees(count));

        // Act
        var result = await ExternalsConfiguration.Read(repository.Path, Cancel);

        // Assert
        result.ShouldBeSuccess();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    public async Task Another_number_of_accepted_tree_digests_is_refused(int count)
    {
        // Arrange
        using var repository = ExternalsDeclaration.Repository(ExternalsDeclaration.WithAcceptedTrees(count));

        // Act
        var result = await ExternalsConfiguration.Read(repository.Path, Cancel);

        // Assert
        var error = result.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        error.Detail.ShouldBe(".config/sharedkernel-externals.json: $.archives[0] (share/tool): acceptedTreeSha256 must hold 1 to 8 values.");
    }

    [Theory]
    [InlineData("Share/Tool")]
    [InlineData("Share/Tool/run")]
    [InlineData("SHARE")]
    public void Targets_that_differ_only_in_case_collide_where_the_file_system_ignores_case(string target)
    {
        // Arrange
        var document = ExternalsDeclaration.Document("""{"version":1,"archives":[{ARCHIVE}],"executables":[{EXECUTABLE,"target":"TARGET"}]}""".Replace("TARGET", target, StringComparison.Ordinal));
        Action ignoringCase = () => ExternalsConfiguration.Validate(document, StringComparer.OrdinalIgnoreCase);

        // Act
        var exception = ignoringCase.ShouldThrow<InvalidOperationException>();
        var withCase = ExternalsConfiguration.Validate(document, StringComparer.Ordinal);

        // Assert
        exception.Message.ShouldContain("the target is", StringComparison.Ordinal);
        withCase.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_null_root_is_rejected()
    {
        // Arrange
        Func<Task> read = static async () => await ExternalsConfiguration.Read(null!, Cancel);

        // Act, Assert
        await read.ShouldThrow<ArgumentNullException>();
    }
}
