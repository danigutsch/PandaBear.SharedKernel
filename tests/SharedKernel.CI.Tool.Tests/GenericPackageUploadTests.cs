namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// Tests <c>upload-generic-package</c>, which uploads one file as a generic package of a Forgejo instance and requires
/// that the address then serves the same bytes without credentials.
/// </summary>
[TestScope(TestScope.Component)]
public sealed class GenericPackageUploadTests
{
    private const string Put = "PUT";
    private const string Get = "GET";

    [Fact]
    public async Task An_upload_sends_the_file_once_with_the_token_and_prints_the_address_that_serves_it_without_credentials()
    {
        // Arrange
        using var package = new GenericPackageScenario();

        // Act
        var run = await package.Upload();

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldBe(
            $"Uploaded inputs.tar as {GenericPackageScenario.Address}: {package.Content.Length} bytes, SHA-256 {package.Sha256}, served without credentials.\n");
        run.Output.ShouldNotContain(GenericPackageScenario.Token, "The token is never written.");
        package.Registry.Files[GenericPackageScenario.Address].ShouldBe(package.Content);
        FakePackageRequest[] requests = [.. package.Registry.Requests];
        requests.ShouldBe(
            [
                new FakePackageRequest(Put, GenericPackageScenario.Address, "token " + GenericPackageScenario.Token),
                new FakePackageRequest(Get, GenericPackageScenario.Address, null),
            ],
            "The upload carries the token and the check of the address carries none.");
    }

    [Fact]
    public async Task An_uploaded_archive_is_fetched_with_the_printed_address_and_hash()
    {
        // Arrange
        using var package = new GenericPackageScenario();
        var upload = await package.Upload();

        // Act
        var run = await package.Fetch(GenericPackageScenario.Address, package.Sha256);

        // Assert
        upload.ShouldSucceed();
        upload.Output.ShouldContain(GenericPackageScenario.Address + ": ", StringComparison.Ordinal);
        upload.Output.ShouldContain("SHA-256 " + package.Sha256, StringComparison.Ordinal);
        run.ShouldSucceed();
        run.Output.ShouldBe($"Fetched 1 file into {Path.Combine(package.Base, "fetched")}.\n");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public async Task An_upload_without_a_token_sends_no_request(string? token)
    {
        // Arrange
        using var package = new GenericPackageScenario { EnvironmentToken = token };

        // Act
        var run = await package.Upload();

        // Assert
        run.ShouldFailWithoutTheToken("Set FORGEJO_TOKEN to a token that may write the packages of team; no request was sent.");
        package.Registry.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_upload_that_the_instance_refuses_names_the_answer_and_checks_no_download()
    {
        // Arrange
        using var package = new GenericPackageScenario { EnvironmentToken = "another-token-canary" };

        // Act
        var run = await package.Upload();

        // Assert
        run.ShouldFailWithoutTheToken(
            $"PUT {GenericPackageScenario.Address} returned 401 Unauthorized. FORGEJO_TOKEN must hold a token that may write the packages of team.");
        run.Error.ShouldNotContain("another-token-canary", "The refused token is never written.");
        package.Registry.Requests.ShouldHaveSingleItem().Method.ShouldBe(Put);
    }

    [Fact]
    public async Task An_upload_never_replaces_a_file_of_an_existing_version()
    {
        // Arrange
        using var package = new GenericPackageScenario();
        byte[] existing = [1, 2, 3];
        package.Registry.Files[GenericPackageScenario.Address] = existing;

        // Act
        var run = await package.Upload();

        // Assert
        run.ShouldFailWithoutTheToken(
            $"{GenericPackageScenario.Address} already exists, and a file of a package version is never replaced. Upload the file as another version.");
        package.Registry.Files[GenericPackageScenario.Address].ShouldBe(existing);
    }

    [Fact]
    public async Task An_upload_fails_when_the_address_does_not_serve_the_file_without_credentials()
    {
        // Arrange
        using var package = new GenericPackageScenario();
        package.Registry.OwnerIsPublic = false;

        // Act
        var run = await package.Upload();

        // Assert
        run.ShouldFailWithoutTheToken(
            $"The file was uploaded, but {GenericPackageScenario.Address} does not serve it without credentials: GET {GenericPackageScenario.Address} returned 404 NotFound. "
            + "The packages of an owner are public only when the owner is.");
        package.Registry.Requests[^1].ShouldBe(new FakePackageRequest(Get, GenericPackageScenario.Address, null), "The check never sends the token.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public async Task An_upload_fails_when_the_address_serves_other_bytes(int lengthChange)
    {
        // Arrange
        using var package = new GenericPackageScenario();
        package.Registry.Serve = stored => lengthChange > 0 ? [.. stored, 0] : stored[..^1];

        // Act
        var run = await package.Upload();

        // Assert
        run.ShouldFailWithoutTheToken($"The file was uploaded, but {GenericPackageScenario.Address} serves other bytes without credentials than the file has.");
    }

    [Fact]
    public async Task A_file_with_another_hash_than_the_given_one_is_not_uploaded()
    {
        // Arrange
        using var package = new GenericPackageScenario();

        // Act
        var run = await package.Upload("team", "image-inputs", "1", "inputs.tar", new string('0', 64));

        // Assert
        run.ShouldFailWithoutTheToken($"{Path.Combine(package.Base, "inputs.tar")} does not match the given SHA-256; no request was sent.");
        package.Registry.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_file_is_not_uploaded()
    {
        // Arrange
        using var package = new GenericPackageScenario();

        // Act
        var run = await package.Upload("team", "image-inputs", "1", "absent.tar", package.Sha256);

        // Assert
        run.ShouldFailWithoutTheToken($"{Path.Combine(package.Base, "absent.tar")} is not a file; no request was sent.");
        package.Registry.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("te/am", "image-inputs", "1", "--owner")]
    [InlineData("team", "image inputs", "1", "--package")]
    [InlineData("team", "image-inputs", "1/2", "--package-version")]
    [InlineData("team", "image-inputs", "..", "--package-version")]
    public async Task A_name_that_could_change_the_address_is_a_command_line_error(string owner, string package, string version, string option)
    {
        // Arrange
        using var scenario = new GenericPackageScenario();

        // Act
        var run = await scenario.Upload(owner, package, version, "inputs.tar", scenario.Sha256);

        // Assert
        run.ShouldFail(1, option + " requires letters, digits, '.', '-', '+' and '_', and more than dots: ");
        scenario.Registry.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_file_whose_name_the_registry_does_not_accept_is_not_uploaded()
    {
        // Arrange
        using var package = new GenericPackageScenario();
        var file = Path.Combine(package.Base, "image inputs.tar");
        await File.WriteAllBytesAsync(file, package.Content, TestContext.Current.CancellationToken);

        // Act
        var run = await package.Upload("team", "image-inputs", "1", "image inputs.tar", package.Sha256);

        // Assert
        run.ShouldFailWithoutTheToken($"The name of {file} must hold only letters, digits, '.', '-', '+' and '_', and more than dots; no request was sent.");
        package.Registry.Requests.ShouldBeEmpty();
    }
}
