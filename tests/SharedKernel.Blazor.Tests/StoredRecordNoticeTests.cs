namespace SharedKernel.Blazor.Tests;

/// <summary>Tests the notices of a stored record that was saved or changed by someone else.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class StoredRecordNoticeTests : BunitContext
{
    [Fact]
    public void A_repeated_create_without_an_earlier_version_renders_nothing()
    {
        // Arrange & Act
        var cut = Render<RepeatedCreateNotice>(parameters => parameters
            .Add(component => component.Status, RepeatedCreateStatus.None)
            .Add(component => component.RecordName, "tour")
            .Add(component => component.RecordHref, "/tours/1"));

        // Assert
        cut.Markup.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void A_change_by_others_names_the_record_and_links_to_it_in_a_new_tab()
    {
        // Arrange & Act
        var cut = Render<RepeatedCreateNotice>(parameters => parameters
            .Add(component => component.Status, RepeatedCreateStatus.ChangedByOthers)
            .Add(component => component.RecordName, "tour")
            .Add(component => component.RecordHref, "/tours/1")
            .AddUnmatched("class", "alert"));

        // Assert
        var notice = cut.Find("div");
        notice.GetAttribute("role").ShouldBe("alert");
        notice.GetAttribute("class").ShouldBe("alert");
        notice.TextContent.ShouldContain("This tour was changed by someone else", StringComparison.Ordinal);
        var link = cut.Find("a");
        link.GetAttribute("href").ShouldBe("/tours/1");
        link.GetAttribute("target").ShouldBe("_blank");
        link.GetAttribute("rel").ShouldBe("noopener");
        link.TextContent.ShouldBe("Open the saved tour in a new tab");
    }

    [Fact]
    public void A_form_that_can_save_its_changes_shows_no_link_for_an_earlier_version()
    {
        // Arrange & Act
        var cut = Render<RepeatedCreateNotice>(parameters => parameters
            .Add(component => component.Status, RepeatedCreateStatus.ChangesNotSaved)
            .Add(component => component.RecordName, "tour")
            .Add(component => component.RecordHref, "/tours/1")
            .Add(component => component.CanSave, true));

        // Assert
        cut.Markup.ShouldContain("Your latest changes are not saved yet.", StringComparison.Ordinal);
        cut.FindAll("a").ShouldBeEmpty();
    }

    [Fact]
    public void A_form_that_cannot_save_its_changes_links_in_this_tab_when_asked()
    {
        // Arrange & Act
        var cut = Render<RepeatedCreateNotice>(parameters => parameters
            .Add(component => component.Status, RepeatedCreateStatus.ChangesNotSaved)
            .Add(component => component.RecordName, "request")
            .Add(component => component.RecordHref, "/requests#r-1")
            .Add(component => component.OpensNewTab, false));

        // Assert
        var link = cut.Find("a");
        link.TextContent.ShouldBe("Go to the saved request");
        link.HasAttribute("target").ShouldBeFalse();
        link.HasAttribute("rel").ShouldBeFalse();
    }

    [Fact]
    public void The_texts_of_a_repeated_create_notice_can_be_localized()
    {
        // Arrange
        var texts = new RepeatedCreateNoticeTexts
        {
            ChangedByOthersFormat = "O {0} foi alterado por outra pessoa.",
            OpenInNewTabFormat = "Abrir {0}",
        };

        // Act
        var cut = Render<RepeatedCreateNotice>(parameters => parameters
            .Add(component => component.Status, RepeatedCreateStatus.ChangedByOthers)
            .Add(component => component.RecordName, "passeio")
            .Add(component => component.RecordHref, "/p/1")
            .Add(component => component.Texts, texts));

        // Assert
        cut.Find("div").TextContent.ShouldContain("O passeio foi alterado por outra pessoa.", StringComparison.Ordinal);
        cut.Find("a").TextContent.ShouldBe("Abrir passeio");
    }

    [Fact]
    public void A_repeated_create_notice_refuses_a_blank_record_name_and_address()
    {
        // Arrange & Act
        var render = () => Render<RepeatedCreateNotice>(parameters => parameters
            .Add(component => component.Status, RepeatedCreateStatus.ChangedByOthers)
            .Add(component => component.RecordName, " ")
            .Add(component => component.RecordHref, "/x"));

        // Assert
        render.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void A_changed_record_notice_is_hidden_until_shown()
    {
        // Arrange & Act
        var cut = Render<ChangedRecordNotice>(parameters => parameters
            .Add(component => component.Show, false)
            .Add(component => component.RecordName, "customer")
            .Add(component => component.RecordHref, "/customers/1"));

        // Assert
        cut.Markup.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void A_changed_record_notice_links_to_the_current_record_in_a_new_tab()
    {
        // Arrange & Act
        var cut = Render<ChangedRecordNotice>(parameters => parameters
            .Add(component => component.Show, true)
            .Add(component => component.RecordName, "customer")
            .Add(component => component.RecordHref, "/customers/1"));

        // Assert
        cut.Find("div").GetAttribute("role").ShouldBe("alert");
        cut.Find("div").TextContent.ShouldBe(
            "This customer was changed after you opened it. Your changes are not saved. Open the current customer in a new tab to make your changes there.");
        var link = cut.Find("a");
        link.GetAttribute("href").ShouldBe("/customers/1");
        link.GetAttribute("rel").ShouldBe("noopener");
    }

    [Fact]
    public void The_texts_of_a_changed_record_notice_can_be_localized()
    {
        // Arrange
        var texts = new ChangedRecordNoticeTexts { MessageFormat = "{0} mudou.", LinkFormat = "Abrir {0}", AfterLinkFormat = " ali." };

        // Act
        var cut = Render<ChangedRecordNotice>(parameters => parameters
            .Add(component => component.Show, true)
            .Add(component => component.RecordName, "cliente")
            .Add(component => component.RecordHref, "/c/1")
            .Add(component => component.Texts, texts));

        // Assert
        cut.Find("div").TextContent.ShouldBe("cliente mudou. Abrir cliente ali.");
    }

    [Fact]
    public void A_changed_record_notice_refuses_a_blank_address()
    {
        // Arrange & Act
        var render = () => Render<ChangedRecordNotice>(parameters => parameters
            .Add(component => component.Show, true)
            .Add(component => component.RecordName, "customer")
            .Add(component => component.RecordHref, ""));

        // Assert
        render.ShouldThrow<ArgumentException>();
    }
}
