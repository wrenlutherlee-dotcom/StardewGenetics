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

## Current boundary

This adapter does not commit Core state, consume the seed, invoke vanilla planting, or expose a gameplay entry point. It must be composed into the existing planting order:

1. Call vanilla HoeDirt.plant and capture the created Crop.
2. Bind the candidate Core individual to that Crop.
3. Consume exactly one seed from the preflighted player slot.
4. Rescan combined player/loaded-crop inventory and compare the exact Core projection.
5. Commit or enter recovery isolation.

No gameplay planting is enabled until the complete joint transaction and real SMAPI acceptance are finished.
