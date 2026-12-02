using SharedKernel.Terminal.Gui.Testing;
using Terminal.Gui.App;
using Terminal.Gui.Drivers;
using Terminal.Gui.Input;

namespace SharedKernel.Secrets.Tool.Tests;

/// <summary>Drives the ordinary interactive browser in the buffer-only ANSI terminal on the calling thread.</summary>
internal sealed class BrowserSession
{
    /// <summary>Gets the selection observed when the browser first opens.</summary>
    internal string? Selected { get; private set; }

    /// <summary>Runs the normal browser event loop and closes its window with Escape or cancellation.</summary>
    internal async Task<int> Run(SecretsRepository repository, bool cancel)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromSeconds(15));
        var oldDriverIo = Environment.GetEnvironmentVariable("DisableRealDriverIO");
        Environment.SetEnvironmentVariable("DisableRealDriverIO", "1");
        Application.InstanceCreated += UseBufferOnlyDriver;
        Application.InstanceInitialized += DriveTerminal;
        try
        {
            return await SecretsBrowser.Run(repository, true, TextWriter.Null, static (_, _) => throw new InvalidOperationException("This session only browses metadata."), cancellation.Token);
        }
        finally
        {
            Application.InstanceCreated -= UseBufferOnlyDriver;
            Application.InstanceInitialized -= DriveTerminal;
            Environment.SetEnvironmentVariable("DisableRealDriverIO", oldDriverIo);
        }

        void DriveTerminal(object? sender, EventArgs<IApplication> args)
        {
            var app = args.Value;
            app.Driver.ShouldNotBeNull().Clipboard = new FakeClipboard();
            app.Iteration += (_, _) =>
            {
                if (Selected is not null || app.TopRunnable is not SecretsBrowserWindow window)
                {
                    return;
                }

                Selected = window.SelectedFile;
                if (cancel)
                {
                    cancellation.Cancel();
                }
                else
                {
                    HeadlessTerminal.Press(app, Key.Esc);
                }
            };
        }
    }

    private static void UseBufferOnlyDriver(object? sender, EventArgs<IApplication> args) =>
        args.Value.ForceDriver = DriverRegistry.Names.ANSI;
}
