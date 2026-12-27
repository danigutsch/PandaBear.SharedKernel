using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using SharedKernel.CodeAnalysis;
using SharedKernel.Terminal.Gui;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace SharedKernel.Secrets.Tool;

/// <summary>Lists encrypted files and shows the selected file's public metadata.</summary>
[SuppressMessage(RuleCategories.Usage, RuleIds.CA2213, Justification = "The window owns and disposes its subviews.")]
internal sealed class SecretsBrowserWindow : Window
{
    private readonly SecretsRepository repository;
    private readonly IReadOnlyList<string> files;
    private readonly CancellationToken cancellationToken;
    private readonly int initialIndex;
    private readonly ListView fileList;
    private readonly Label heading;
    private readonly TableView details;
    private readonly Label help;

    /// <summary>Builds a browser for discovered files in one repository.</summary>
    public SecretsBrowserWindow(SecretsRepository repository, IReadOnlyList<string> files, string? selected, string status, CancellationToken cancellationToken)
    {
        this.repository = repository;
        this.files = files;
        initialIndex = selected is null ? 0 : Math.Max(0, Array.IndexOf(files.ToArray(), selected));
        this.cancellationToken = cancellationToken;
        Title = "Encrypted files";
        var navigation = new FrameView { Title = "Files" };
        fileList = TerminalViews.CreateList();
        fileList.SetSource(new ObservableCollection<string>(files.Select(TerminalText.OneLine)));
        navigation.Add(fileList);
        heading = new Label();
        details = TerminalViews.CreateDetail();
        ListDetailLayout.Position(navigation, heading, details);
        help = new Label { Y = Pos.AnchorEnd(2), Width = Dim.Fill(), Text = TerminalText.OneLine(status) };
        var commands = new StatusBar();
        commands.Add(new Shortcut(Key.F2, "Review / edit", Choose, string.Empty));
        commands.Add(new Shortcut(Key.F3, "Move", Move, string.Empty));
        commands.Add(new Shortcut(Key.F4, "Creation rules", () => Finish(BrowserAction.EditRules, SelectedPath), string.Empty));
        commands.Add(new Shortcut(Key.Esc, "Close", () => App?.RequestStop(this), string.Empty));
        Add(navigation, heading, details, help, commands);
        fileList.ValueChanged += (_, _) => ShowSelection();
        ShowSelection();
    }

    /// <summary>Gets the displayed path of the selected file, or the empty-state text.</summary>
    public string SelectedFile => heading.Text;

    /// <summary>Gets the public metadata currently displayed.</summary>
    public ITableSource? Details => details.Table;

    /// <summary>Gets the action and selected repository path requested by the operator.</summary>
    public (BrowserAction Action, string? File) Request { get; private set; }

    private string? SelectedPath => fileList.SelectedItem is int index && (uint)index < (uint)files.Count ? files[index] : null;

    private void Choose()
    {
        if (SelectedPath is { } file)
        {
            Finish(BrowserAction.EditFile, file);
        }
    }

    private void Move()
    {
        if (SelectedPath is not { } source || App is not { } app)
        {
            return;
        }

        if (TerminalDialogs.Unavailable(app, 66, 14) is { } reason)
        {
            help.Text = reason;
            return;
        }

        using var dialog = new SecretFileMoveDialog(repository, source, cancellationToken);
        app.Run(dialog, null);
        if (dialog.Result is { } destination)
        {
            Finish(BrowserAction.Moved, destination);
        }
    }

    private void Finish(BrowserAction action, string? file)
    {
        Request = (action, file);
        App?.RequestStop(this);
    }

    /// <inheritdoc />
    protected override void OnIsRunningChanged(bool newIsRunning)
    {
        base.OnIsRunningChanged(newIsRunning);
        if (newIsRunning)
        {
            fileList.SetFocus();
            fileList.SelectedItem = files.Count == 0 ? null : initialIndex;
        }
    }

    [RuleExemption(RuleIds.SKSTYLE036, "The terminal raises the selection event on its own loop, which takes a synchronous handler.")]
    private void ShowSelection()
    {
        if (fileList.SelectedItem is not int index || (uint)index >= (uint)files.Count)
        {
            heading.Text = files.Count == 0 ? "No encrypted files found." : "Select an encrypted file.";
            details.Table = null;
            return;
        }

        string file = files[index];
        heading.Text = TerminalText.OneLine(file);
        var inspection = repository.InspectFile(file, cancellationToken).GetAwaiter().GetResult();
        details.Table = new RowTableSource(["Field", "Value"], SecretFileDetails.Rows(inspection));
    }
}
