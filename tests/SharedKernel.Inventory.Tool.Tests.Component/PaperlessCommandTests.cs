namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the protected document receipt is available through the installed command tree.</summary>
public sealed class PaperlessCommandTests
{
    [Fact]
    public void Exposes_an_explicit_document_original_verification_command()
    {
        // Arrange
        var root = InventoryCommandLine.Create();

        // Act
        var parsed = root.Parse(["documents", "verify", "--site", "sample.yaml", "--service", "archive", "--age-identity", "operator.age"]);

        // Assert
        parsed.Errors.ShouldBeEmpty();
        parsed.CommandResult.Command.Name.ShouldBe("verify");
    }

    [Fact]
    public void Exposes_an_explicit_native_export_audit_command()
    {
        // Act
        var parsed = InventoryCommandLine.Create().Parse(["documents", "verify-export", "--site", "sample.yaml", "--service", "archive", "--directory", "retained-export",
            "--manifest-sha256", new string('a', 64), "--metadata-sha256", new string('b', 64), "--expected-count", "2"]);

        // Assert
        parsed.Errors.ShouldBeEmpty();
        parsed.CommandResult.Command.Name.ShouldBe("verify-export");
    }

    [Theory]
    [InlineData("valid", 0)]
    [InlineData("missing-site", 2)]
    [InlineData("wrong-service", 2)]
    [InlineData("wrong-digest", 1)]
    public async Task Reports_the_result_of_a_selected_archive_audit(string scenario, int exit)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        const string metadata = """{"version":"3.4.2","__crypto__":{"__key_algo__":"pbkdf2_sha256","__key_iters__":1000000,"__key_size__":32,"__salt_hex__":"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"}}""";
        const string original = "Cedar document archive receipt for the synthetic orchard inventory.\n";
        var digest = PaperlessExportFixture.Digest(original);
        var manifest = "[{\"model\":\"documents.document\",\"pk\":1,\"fields\":{\"checksum\":\"" + digest + "\",\"archive_checksum\":null},\"__exported_file_name__\":\"original.txt\"}]";
        await PaperlessExportFixture.Write(root.Path, "metadata.json", metadata);
        await PaperlessExportFixture.Write(root.Path, "manifest.json", manifest);
        await PaperlessExportFixture.Write(root.Path, "original.txt", original);
        var site = scenario == "missing-site" ? Path.Join(root.Path, "absent.yaml") : Path.Join(AppContext.BaseDirectory, "Sites", "paperless.yaml");
        var selected = scenario == "wrong-service" ? "other" : "archive";
        var parsed = InventoryCommandLine.Create().Parse(["documents", "verify-export", "--site", site, "--service", selected, "--directory", root.Path,
            "--manifest-sha256", scenario == "wrong-digest" ? new string('c', 64) : PaperlessExportFixture.Digest(manifest),
            "--metadata-sha256", PaperlessExportFixture.Digest(metadata), "--expected-count", "1"]);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var result = await parsed.InvokeAsync(new System.CommandLine.InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(exit);
    }
}
