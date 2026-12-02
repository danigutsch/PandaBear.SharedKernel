using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using SharedKernel.Terminal.Gui;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace SharedKernel.Secrets.Tool;

/// <summary>Lists encrypted files and shows the selected file's public metadata.</summary>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The window owns and disposes its subviews.")]
internal sealed class SecretsBrowserWindow : Window
{
    private readonly SecretsRepository repository;
    private readonly IReadOnlyList<string> files;
    private readonly CancellationToken cancellationToken;
    private readonly ListView fileList;
    private readonly Label heading;
    private readonly TableView details;

    /// <summary>Builds a browser for discovered files in one repository.</summary>
    public SecretsBrowserWindow(SecretsRepository repository, IReadOnlyList<string> files, CancellationToken cancellationToken)
    {
        this.repository = repository;
        this.files = files;
        this.cancellationToken = cancellationToken;
        Title = "Encrypted files";
        var navigation = new FrameView { Title = "Files" };
        fileList = TerminalViews.CreateList();
        fileList.SetSource(new ObservableCollection<string>(files.Select(TerminalText.OneLine)));
        navigation.Add(fileList);
        heading = new Label();
        details = TerminalViews.CreateDetail();
        ListDetailLayout.Position(navigation, heading, details);
        var help = new Label { Y = Pos.AnchorEnd(2), Width = Dim.Fill(), Text = "Use arrow keys to browse. Esc closes the browser." };
        Add(navigation, heading, details, help);
        fileList.ValueChanged += (_, _) => ShowSelection();
        ShowSelection();
    }

    /// <summary>Gets the displayed path of the selected file, or the empty-state text.</summary>
    internal string SelectedFile => heading.Text;

    /// <summary>Gets the public metadata currently displayed.</summary>
    internal ITableSource? Details => details.Table;

    /// <inheritdoc />
    protected override void OnIsRunningChanged(bool newIsRunning)
    {
        base.OnIsRunningChanged(newIsRunning);
        if (newIsRunning)
        {
            fileList.SetFocus();
            fileList.SelectedItem = files.Count == 0 ? null : 0;
        }
    }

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
