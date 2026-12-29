using System.Globalization;
using SharedKernel.IO;
using SharedKernel.Secrets;

namespace SharedKernel.Backups.Restic;

/// <summary>The <c>fleet</c> section: the machines whose backups an inventory describes.</summary>
/// <param name="Inventory">
/// The JSON file with the inventory, relative to the repository root. With <paramref name="AgeIdentityFile"/> it is a SOPS document whose
/// recipients must be those of the creation rules in <c>.config/sharedkernel-secrets.json</c>, and without it a plain file.
/// </param>
/// <param name="Vault">The program that prints the passwords of the machines.</param>
/// <param name="AgeIdentityFile">
/// The age identity file that decrypts the inventory, as an absolute path or below <c>~/</c>, or <see langword="null"/> for a plain inventory.
/// </param>
/// <param name="Proofs">What a restore proof checks for a machine.</param>
/// <param name="Server">
/// The HTTPS address that the server of the inventory must have, so that a changed inventory cannot send passwords elsewhere. Required for a
/// plain inventory.
/// </param>
public sealed record FleetDeclaration(
    string Inventory,
    VaultDeclaration Vault,
    string? AgeIdentityFile = null,
    IReadOnlyList<MachineProofsDeclaration>? Proofs = null,
    string? Server = null)
{
    /// <summary>Gets the first problem of the section, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        { AgeIdentityFile: null } when EncryptedFilePath.Create(Inventory).IsSuccess =>
            "ageIdentityFile is required for a SOPS document. A plain inventory is a .json file with another name than *.sops.*.",
        { AgeIdentityFile: null } when !IsPlainFile(Inventory) => "inventory must be the path of a .json file relative to the repository root.",
        { AgeIdentityFile: null, Server: null } => "server is required without ageIdentityFile.",
        { AgeIdentityFile: not null } when EncryptedFilePath.Create(Inventory) is not { IsSuccess: true, Value.Format: SopsFormat.Json } =>
            "inventory must be the relative path of a SOPS JSON document, *.sops.json; a plain file has no ageIdentityFile.",
        { AgeIdentityFile: not null } when !BackupRules.IsHomePath(AgeIdentityFile) => "ageIdentityFile must be an absolute path or start with ~/.",
        { Server: not null } when BackupRules.Endpoint(Server) is null => "server must be an HTTPS address without user information, a query, or an escape.",
        { Vault.Problem: { } vault } => "vault." + vault,
        _ => ProofsProblem(),
    };

    private static bool IsPlainFile(string path) =>
        RepositoryPath.IsValid(path) && BackupRules.IsText(path, EncryptedFilePath.MaxLength) && path.EndsWith(".json", StringComparison.Ordinal);

    private string? ProofsProblem()
    {
        HashSet<string> machines = new(StringComparer.Ordinal);
        for (var index = 0; index < (Proofs?.Count ?? 0); index++)
        {
            // WHY: JSON can hold null entries in spite of the type.
            var problem = (MachineProofsDeclaration?)Proofs![index] is { } proofs
                ? proofs.Problem ?? (machines.Add(proofs.Machine) ? null : "machine is declared more than once.")
                : "value must be an object.";
            if (problem is not null)
            {
                return string.Create(CultureInfo.InvariantCulture, $"proofs[{index}].{problem}");
            }
        }

        return null;
    }
}
