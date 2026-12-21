using Microsoft.AspNetCore.Components.Forms;

namespace SharedKernel.Blazor.Tests;

/// <summary>Puts messages on a form the way a validator of the page does, apart from the server validation under test.</summary>
internal static class FormMessageFixtures
{
    /// <summary>Adds a message on a field of the form's model to a new message store.</summary>
    /// <param name="context">The edit context.</param>
    /// <param name="field">The field name, or an empty name for the model itself.</param>
    /// <param name="message">The message.</param>
    /// <returns>The store that holds the message.</returns>
    public static ValidationMessageStore AddClientMessage(this EditContext context, string field, string message)
    {
        var store = new ValidationMessageStore(context);
        store.Add(new FieldIdentifier(context.Model, field), message);
        return store;
    }
}
