using SharedKernel.Secrets.Review;
using SharedKernel.Terminal.Gui.Testing;
using Terminal.Gui.App;
using Terminal.Gui.Drivers;
using Terminal.Gui.Input;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Drives the ordinary interactive browser in the buffer-only ANSI terminal through its asynchronous operations.</summary>
internal sealed class BrowserSession
{
    /// <summary>Gets the selection observed when the browser first opens.</summary>
    public string? Selected { get; private set; }

    /// <summary>Runs the normal browser event loop and closes its window with Escape or cancellation.</summary>
    public async Task<int> Run(SecretsRepository repository, bool cancel)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromSeconds(15));
        return await Drive(
            async () => await SecretsBrowser.Run(repository, true, TextWriter.Null, static (_, _) => throw new InvalidOperationException("This session only browses metadata."), cancellation.Token),
            app =>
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
            });
    }

    /// <summary>Drives each new application on its GUI thread, restoring global driver hooks when the operation finishes.</summary>
    public static async Task<T> Drive<T>(Func<Task<T>> run, Action<IApplication> iteration, Action? initialized = null)
    {
        var oldDriverIo = Environment.GetEnvironmentVariable("DisableRealDriverIO");
        Environment.SetEnvironmentVariable("DisableRealDriverIO", "1");
        // WHY: Terminal.Gui's two lifecycle events are thread-local. Follow only this command's execution
        // context when a native read or write resumes its next window on a thread-pool thread.
        var active = new AsyncLocal<bool>(change =>
        {
            if (change.CurrentValue)
            {
                Application.InstanceCreated += UseBufferOnlyDriver;
                Application.InstanceInitialized += DriveTerminal;
            }
            else
            {
                Application.InstanceCreated -= UseBufferOnlyDriver;
                Application.InstanceInitialized -= DriveTerminal;
            }
        })
        {
            Value = true,
        };
        try
        {
            return await run();
        }
        finally
        {
            active.Value = false;
            Environment.SetEnvironmentVariable("DisableRealDriverIO", oldDriverIo);
        }

        void DriveTerminal(object? sender, EventArgs<IApplication> args)
        {
            var app = args.Value;
            app.Driver.ShouldNotBeNull().Clipboard = new FakeClipboard();
            app.Driver.SetScreenSize(80, 24);
            app.Iteration += (_, _) => iteration(app);
            initialized?.Invoke();
        }
    }

    private static void UseBufferOnlyDriver(object? sender, EventArgs<IApplication> args) =>
        args.Value.ForceDriver = DriverRegistry.Names.ANSI;
}
