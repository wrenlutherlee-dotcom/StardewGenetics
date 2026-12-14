# Crop identity binding / 作物遗传身份绑定

## Binding model

A field crop is represented by one active Core individual. Its physical Crop ModData stores only the versioned save/material reference using the same key and codec as item bindings. The Core candidate record remains authoritative for species, schema, ploidy, chromosomes, genes, annotations and lineage. Host must never synthesize a replacement genome when a binding is missing or invalid.

Planting preparation already defines the Core-side inventory transition: a single seed material moves from the player slot to the canonical crop slot without changing identity; a seed stack is split into a one-unit child material, leaving the remaining seed batch in the player slot. The crop adapter therefore receives the resulting candidate material ID, not a newly invented identity.

## Host binding checks

Before writing, Host verifies:
- The main player is authoritative and the target is the current loaded location.
- The exact HoeDirt still contains the exact Crop instance at the expected tile.
- Crop.netSeedIndex matches the expected resolved seed ID.
- The explicit MaterialRoles.Plant mapping resolves that seed ID to the expected species.
- The crop's complete ModData snapshot still matches the preflight snapshot and has no existing material binding.
- The candidate lifecycle contains the exact material ID as an active, quantity-one Individual of the mapped species.

Only then is a versioned binding reference written. The binding rollback removes that key only if the same Crop remains at the same tile and all other ModData entries still exactly match the original snapshot. The enclosing vanilla-Crop rollback also compares against the ModData captured immediately after Crop creation, so it will not delete a Crop whose unrelated ModData changed during the transaction. Any unexpected mutation yields RecoveryRequired; Host must quarantine the transaction instead of overwriting unrelated state.

## Current integration

The Crop binding adapter is composed into the production planting mutation batch:

1. Call vanilla `HoeDirt.plant` and capture the exact created Crop.
2. Bind the candidate Core individual to that Crop.
3. Consume exactly one seed from the preflighted player slot.
4. Rescan combined player/loaded-crop inventory and compare the exact Core projection.
5. Commit or enter recovery isolation.

The main-player `Object.placementAction` hook routes explicitly mapped ordinary seeds through this joint transaction. The vanilla placement helper's independent seed decrement is suppressed; the joint transaction is the sole seed-consumption owner. This is code-wired, not live-game accepted.

## Recovery evidence

A missing entry in the genetic inventory snapshot is not, by itself, proof that a physical slot is empty. The recovery address validator now cross-checks each affected physical slot against the snapshot:

- Empty physical slot + no binding + no observed genetic slot is valid empty evidence.
- Occupied physical slot + valid binding + matching observed genetic slot is valid material evidence.
- An occupied but unbound item or Crop is invalid evidence, not an empty slot.
- A binding that cannot be resolved into the complete inventory snapshot is also invalid.

This prevents an unbound Crop left behind by a failed binding/rollback from being mistaken for an empty crop slot, which could otherwise falsely confirm rollback and clear the recovery journal. The same rule applies to player inventory slots, preventing an unrelated or unbound item from being mistaken for a consumed seed.

This validation remains limited to the host player's backpack and loaded ordinary HoeDirt crops. Containers, unloaded locations, garden pots and multiplayer inventories are not included. Real SMAPI save-failure, process-interruption and local gameplay acceptance remain pending.
