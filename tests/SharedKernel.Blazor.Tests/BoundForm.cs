using Microsoft.AspNetCore.Components.Forms;
using static SharedKernel.Blazor.Tests.ServerValidationFixtures;

namespace SharedKernel.Blazor.Tests;

/// <summary>A new form whose server validation binder knows the name and email fields.</summary>
internal sealed class BoundForm : IDisposable
{
    private BoundForm(ServerValidationOptions options)
    {
        Context = new EditContext(new ServerValidationModel());
        Binder = new ServerValidationBinder(Context, options);
    }

    /// <summary>Gets the edit context of the form.</summary>
    public EditContext Context { get; }

    /// <summary>Gets the binder under test.</summary>
    public ServerValidationBinder Binder { get; }

    /// <summary>Gets the messages of the name field.</summary>
    public IEnumerable<string> NameMessages => Context.GetValidationMessages(Context.Field(nameof(ServerValidationModel.Name)));

    /// <summary>Gets the messages of the email field.</summary>
    public IEnumerable<string> EmailMessages => Context.GetValidationMessages(Context.Field(nameof(ServerValidationModel.Email)));

    /// <summary>Gets the messages of every field.</summary>
    public IEnumerable<string> AllMessages => Context.GetValidationMessages();

    /// <summary>Binds a new form with the options of <see cref="Options"/>.</summary>
    /// <param name="change">Changes the options.</param>
    /// <returns>The form; the caller disposes it.</returns>
    public static BoundForm Bound(Func<ServerValidationOptions, ServerValidationOptions>? change = null) =>
        new(change?.Invoke(Options()) ?? Options());

    /// <inheritdoc />
    public void Dispose() => Binder.Dispose();
}
