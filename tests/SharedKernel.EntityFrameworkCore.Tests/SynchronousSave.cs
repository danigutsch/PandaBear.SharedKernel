using Microsoft.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Saves a context synchronously, as code outside an asynchronous method does.</summary>
internal static class SynchronousSave
{
    /// <summary>Saves all changes.</summary>
    /// <param name="context">The context.</param>
    /// <returns>The number of written entries.</returns>
    internal static int Run(DbContext context) => context.SaveChanges();
}
