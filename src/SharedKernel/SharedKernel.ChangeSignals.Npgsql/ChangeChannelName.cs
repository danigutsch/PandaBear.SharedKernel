using SharedKernel.PostgreSql;

namespace SharedKernel.ChangeSignals.Npgsql;

/// <summary>Checks the name of a notification channel.</summary>
internal static class ChangeChannelName
{
    /// <summary>
    /// Returns whether a channel name reads the same in <c>LISTEN</c> and in <c>pg_notify</c>: an unquoted PostgreSQL
    /// identifier without upper-case letters. <c>LISTEN Runs</c> listens on <c>runs</c>, while <c>pg_notify('Runs', ...)</c>
    /// notifies <c>Runs</c>.
    /// </summary>
    /// <param name="value">The candidate name.</param>
    /// <returns><see langword="true"/> when the name is accepted.</returns>
    public static bool IsValid(string? value) => PostgreSqlIdentifier.IsUnquoted(value) && !value!.Any(char.IsAsciiLetterUpper);
}
