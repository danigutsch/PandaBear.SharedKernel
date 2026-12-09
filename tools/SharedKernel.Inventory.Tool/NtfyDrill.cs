namespace SharedKernel.Inventory.Tool;

/// <summary>The reader identity that a drill uses against one server, proven without running the drill.</summary>
/// <param name="Server">The declared server name the drill polls.</param>
/// <param name="User">The ntfy user name of the drill reader.</param>
/// <param name="PasswordReference">The name of the environment variable that holds the reader password.</param>
/// <param name="Topic">The topic the drill polls.</param>
internal sealed record NtfyDrill(string Server, string User, string PasswordReference, string Topic);
