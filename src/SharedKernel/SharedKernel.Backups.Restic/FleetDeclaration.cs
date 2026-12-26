using System.Globalization;
using SharedKernel.Secrets;

namespace SharedKernel.Backups.Restic;

/// <summary>The <c>fleet</c> section: the machines whose backups an encrypted inventory describes.</summary>
/// <param name="Inventory">
/// The SOPS JSON document with the inventory, relative to the repository root. Its recipients must be those of the creation rules in
/// <c>.config/sharedkernel-secrets.json</c>.
/// </param>
/// <param name="AgeIdentityFile">The age identity file that decrypts the inventory, as an absolute path or below <c>~/</c>.</param>
/// <param name="Vault">The program that prints the passwords of the machines.</param>
/// <param name="Proofs">What a restore proof checks for a machine.</param>
public sealed record FleetDeclaration(
    string Inventory, string AgeIdentityFile, VaultDeclaration Vault, IReadOnlyList<MachineProofsDeclaration>? Proofs = null)
{
    /// <summary>Gets the first problem of the section, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when EncryptedFilePath.Create(Inventory) is not { IsSuccess: true, Value.Format: SopsFormat.Json } =>
            "inventory must be the relative path of a SOPS JSON document.",
        _ when !BackupRules.IsHomePath(AgeIdentityFile) => "ageIdentityFile must be an absolute path or start with ~/.",
        { Vault.Problem: { } vault } => "vault." + vault,
        _ => ProofsProblem(),
    };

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
