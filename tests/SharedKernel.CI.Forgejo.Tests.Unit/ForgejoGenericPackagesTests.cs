using System.Net;

namespace SharedKernel.CI.Forgejo.Tests.Unit;

/// <summary>Guards the upload of a file as a generic package and the proof that its address serves it without credentials.</summary>
public sealed class ForgejoGenericPackagesTests
{
    private const string Uploaded = "The file was uploaded, but " + PackageUploadScenario.Address;

    [Fact]
    public async Task An_upload_puts_the_file_with_the_token_and_reads_its_address_without_one()
    {
        // Arrange
        using var upload = new PackageUploadScenario();
        upload.Accept(PackageUploadScenario.Content);

        // Act
        await upload.Upload();

        // Assert
        var put = upload.Api.Requests.ShouldHaveSingleItem();
        put.Method.ShouldBe(HttpMethod.Put);
        put.Message.RequestUri!.ToString().ShouldBe(PackageUploadScenario.Address);
        put.Message.Headers.Authorization!.ToString().ShouldBe("token " + PackageUploadScenario.Token);
        put.Body.ShouldBe("the inputs");
        var get = upload.Download.Requests.ShouldHaveSingleItem();
        get.Message.RequestUri!.ToString().ShouldBe(PackageUploadScenario.Address);
        get.Message.Headers.Authorization.ShouldBeNull("The proof reads the address as anyone would.");
        upload.Output.ToString().ShouldBe(
            $"Uploaded inputs.tar as {PackageUploadScenario.Address}: 10 bytes, SHA-256 {upload.Package.Sha256}, served without credentials.\n");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, " returned 401 Unauthorized. FORGEJO_TOKEN must hold a token that may write the packages of team.")]
    [InlineData(HttpStatusCode.Forbidden, " returned 403 Forbidden. FORGEJO_TOKEN must hold a token that may write the packages of team.")]
    [InlineData(HttpStatusCode.InternalServerError, " returned 500 InternalServerError.")]
    public async Task A_refused_upload_names_the_answer_and_reads_no_address(HttpStatusCode status, string expectedEnd)
    {
        // Arrange
        using var upload = new PackageUploadScenario();
        upload.Api.Enqueue(new HttpResponseMessage(status));

        // Act
        Func<Task> act = upload.Upload;
        var exception = await act.ShouldThrow<HttpRequestException>();

        // Assert
        exception.Message.ShouldBe("PUT " + PackageUploadScenario.Address + expectedEnd);
        exception.StatusCode.ShouldBe(status);
        upload.Download.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_file_that_the_version_already_holds_is_not_replaced()
    {
        // Arrange
        using var upload = new PackageUploadScenario();
        upload.Api.Enqueue(new HttpResponseMessage(HttpStatusCode.Conflict));

        // Act
        Func<Task> act = upload.Upload;
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(
            PackageUploadScenario.Address + " already exists, and a file of a package version is never replaced. Upload the file as another version.");
        upload.Download.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_upload_that_outlasts_its_timeout_fails()
    {
        // Arrange
        using var upload = new PackageUploadScenario();
        using var hanging = new HangingHandler();

        // Act
        Func<Task> act = async () => await upload.Upload(() => hanging, TimeSpan.FromMilliseconds(1));
        var exception = await act.ShouldThrow<TimeoutException>();

        // Assert
        exception.Message.ShouldStartWith("PUT " + PackageUploadScenario.Address + " did not finish within ", StringComparison.Ordinal);
        upload.Download.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_file_sends_no_request()
    {
        // Arrange
        using var upload = new PackageUploadScenario();
        File.Delete(upload.Path);

        // Act
        Func<Task> act = upload.Upload;
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(upload.Path + " is not a file; no request was sent.");
        upload.Api.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_file_with_another_hash_sends_no_request()
    {
        // Arrange
        using var upload = new PackageUploadScenario();
        upload.Package = upload.Package with { Sha256 = new string('0', 64) };

        // Act
        Func<Task> act = upload.Upload;
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(upload.Path + " does not match the given SHA-256; no request was sent.");
        upload.Api.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("the  inputs")]
    [InlineData("THE INPUTS")]
    public async Task An_address_that_serves_other_bytes_fails_the_upload(string served)
    {
        // Arrange
        using var upload = new PackageUploadScenario();
        upload.Accept(System.Text.Encoding.UTF8.GetBytes(served));

        // Act
        Func<Task> act = upload.Upload;
        var exception = await act.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldBe(Uploaded + " serves other bytes without credentials than the file has.");
        upload.Output.ToString().ShouldBeEmpty("No address is printed for a file that it does not serve.");
    }

    [Fact]
    public async Task An_address_that_only_its_owner_can_read_fails_the_upload()
    {
        // Arrange
        using var upload = new PackageUploadScenario();
        upload.Api.Enqueue(new HttpResponseMessage(HttpStatusCode.Created));
        upload.Download.Enqueue(new HttpResponseMessage(HttpStatusCode.NotFound));

        // Act
        Func<Task> act = upload.Upload;
        var exception = await act.ShouldThrow<HttpRequestException>();

        // Assert
        exception.Message.ShouldBe(
            $"{Uploaded} does not serve it without credentials: GET {PackageUploadScenario.Address} returned 404 NotFound. The packages of an owner are public only when the owner is.");
    }

    [Fact]
    public async Task An_address_that_redirects_to_an_unencrypted_address_fails_the_upload_without_blaming_the_visibility()
    {
        // Arrange
        using var upload = new PackageUploadScenario();
        upload.Api.Enqueue(new HttpResponseMessage(HttpStatusCode.Created));
        var redirect = new HttpResponseMessage(HttpStatusCode.Found);
        redirect.Headers.Location = new Uri("http://storage.example/inputs.tar");
        upload.Download.Enqueue(redirect);

        // Act
        Func<Task> act = upload.Upload;
        var exception = await act.ShouldThrow<HttpRequestException>();

        // Assert
        exception.Message.ShouldBe(
            $"{Uploaded} does not serve it without credentials: GET {PackageUploadScenario.Address} redirected to an address that is not HTTPS.");
    }

    [Fact]
    public void The_address_keeps_a_sub_path_of_the_instance()
    {
        // Arrange
        var file = new ForgejoPackageFile(new Uri("https://example.test/forge/"), "team", "tools", "1.2+build", "/work/tools_x64.tar", new string('0', 64));

        // Act
        var address = ForgejoGenericPackages.Address(file);

        // Assert
        address.ToString().ShouldBe("https://example.test/forge/api/packages/team/generic/tools/1.2+build/tools_x64.tar");
    }

    [Theory]
    [InlineData("te/am", "tools", "1")]
    [InlineData("team", "to ols", "1")]
    [InlineData("team", "tools", "..")]
    [InlineData("team", "tools", "")]
    [InlineData("team", "tools", "1?x")]
    public void A_name_that_could_change_the_address_is_refused(string owner, string package, string version)
    {
        // Arrange
        var file = new ForgejoPackageFile(new Uri("https://forge.example"), owner, package, version, "/work/inputs.tar", new string('0', 64));

        // Act
        Func<object?> act = () => ForgejoGenericPackages.Address(file);
        var exception = act.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("file");
    }

    [Fact]
    public void A_file_name_that_the_registry_refuses_is_refused()
    {
        // Arrange
        var file = new ForgejoPackageFile(new Uri("https://forge.example"), "team", "tools", "1", "/work/image inputs.tar", new string('0', 64));

        // Act
        Func<object?> act = () => ForgejoGenericPackages.Address(file);
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(
            $"The name of {Path.GetFullPath("/work/image inputs.tar")} must hold only letters, digits, '.', '-', '+' and '_', and more than dots; no request was sent.");
    }
}
