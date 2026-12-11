namespace SharedKernel.Inventory.Tool;

/// <summary>The kind of Authentik account a command signs in with, which fixes both the declared credential and the privilege check.</summary>
internal enum AuthentikRole
{
    /// <summary>The declared operator, who must be a superuser because the command reads complete listings or applies configuration that only a superuser can see or change completely.</summary>
    Operator,

    /// <summary>The declared delegate, who must not be a superuser because the command only needs delegable model permissions.</summary>
    Delegate
}
