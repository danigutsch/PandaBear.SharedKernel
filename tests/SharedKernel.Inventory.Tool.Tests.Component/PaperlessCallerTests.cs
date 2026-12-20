using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the document readback refuses a token whose account is not the declared ordinary reader, before any document is requested.</summary>
public sealed class PaperlessCallerTests
{
    [Fact]
    public async Task The_declared_ordinary_reader_with_view_document_downloads_the_original()
    {
        // Act
        var (outcome, paths) = await PaperlessCallerSetup.Check(PaperlessCallerSetup.Settings("archive-reader"));

        // Assert
        outcome.IsSuccess.ShouldBeTrue();
        paths.ShouldBe(["/api/documents/1/download/ anonymous", "/api/ui_settings/ token", "/api/documents/1/download/ token"]);
    }

    [Theory]
    [InlineData("archive-reader", true, false, "view_document", "is a superuser")]
    [InlineData("archive-reader", false, true, "view_document", "is a staff member")]
    [InlineData("archive-reader", false, false, "view_tag", "lacks the view_document permission")]
    [InlineData("someone-else", false, false, "view_document", "belongs to account 'someone-else', but the declaration names 'archive-reader'")]
    public async Task A_token_whose_account_does_not_fit_is_refused_before_the_document_is_requested(string user, bool superuser, bool staff, string permission, string fragment)
    {
        // Act
        var (outcome, paths) = await PaperlessCallerSetup.Check(PaperlessCallerSetup.Settings(user, superuser, staff, permission));

        // Assert
        outcome.TryGetError(out var error).ShouldBeTrue();
        error!.Code.ShouldBe(ResultErrorCodes.Forbidden);
        error!.Detail.ShouldContain(fragment, StringComparison.Ordinal);
        error!.Detail.ShouldContain("Nothing was read.", StringComparison.Ordinal);
        paths.ShouldNotContain("/api/documents/1/download/ token");
    }

    [Fact]
    public async Task A_token_that_may_not_read_its_own_settings_is_refused_and_names_the_missing_permission()
    {
        // Act
        var (outcome, paths) = await PaperlessCallerSetup.Check(null, settingsForbidden: true);

        // Assert
        outcome.TryGetError(out var error).ShouldBeTrue();
        error!.Code.ShouldBe(ResultErrorCodes.Forbidden);
        error!.Detail.ShouldContain("view_uisettings", StringComparison.Ordinal);
        error!.Detail.ShouldContain("Nothing was read.", StringComparison.Ordinal);
        paths.ShouldNotContain("/api/documents/1/download/ token");
    }

    [Fact]
    public async Task A_declaration_without_the_reader_is_an_error_before_any_request()
    {
        // Act
        var (outcome, paths) = await PaperlessCallerSetup.Check(PaperlessCallerSetup.Settings("archive-reader"), declaredUser: null);

        // Assert
        outcome.IsSuccess.ShouldBeFalse();
        paths.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"user":{"username":"archive-reader"},"permissions":[]}""")]
    [InlineData("""{"user":{"username":"archive-reader","is_staff":false,"is_superuser":false}}""")]
    public async Task An_answer_that_does_not_report_the_account_is_an_error_and_never_a_pass(string answer)
    {
        // Act
        var (outcome, paths) = await PaperlessCallerSetup.Check(answer);

        // Assert
        outcome.IsSuccess.ShouldBeFalse();
        paths.ShouldNotContain("/api/documents/1/download/ token");
    }
}
