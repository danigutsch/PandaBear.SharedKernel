# PandaBear.SharedKernel.InfrastructureInventory.Sops

Call `InventorySecretVerifier.Verify(inventory, root, cancellationToken)` with the absolute path of a caller-controlled checkout. The verifier validates the declarations, resolves each relative encrypted file under that root, and checks its SOPS metadata against the complete group of public age recipients. Each recipient must have an independently wrapped data key. Threshold key groups fail this check. Keep the checkout stable during verification. Paths containing symbolic links fail validation.

An exact metadata match verifies recipient labels and encrypted-envelope structure. Proof of recovery using the intended identities requires an independent decryption trial under the site operator’s custody.
