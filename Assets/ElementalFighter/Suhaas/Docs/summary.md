# Combos & Ultimate – logic core

All scripts are in the global namespace (`Assets/ElementalFighter/Suhaas/Scripts/`), no asmdef, and use the shared types unchanged.

## Scripts

### `ComboTracker` (MonoBehaviour)
- Fields: `owner` (GameObject), `comboWindow` (default 3s).
- Counts a `CombatEvents.OnHit` only if `Attacker == owner`, Attacker is a child of owner, or owner is a child of Attacker. Null owner/attacker counts nothing.
- Events: `OnComboChanged(int)`, `OnComboReset(int finalCount)`, plus `OnHitCounted(HitEvent)` (extra; used by `UltimateMeter`, fires after the combo is updated).
- Read-only: `CurrentCombo`, `MaxCombo`, `TotalDamageDealt`, `LastElement`, `HasHit`.
- Methods: `ResetCombo()`, `ResetAll()`, `ApplyState(int combo, int maxCombo, float totalDamage)`; `Owner` property for runtime assignment.

### `UltimateMeter` (MonoBehaviour, requires `ComboTracker`)
- Fields: `maxMeter` (100), `baseGain` (5), optional `elementMenu` (`ElementSelectionMenu`), optional `gestureRecognizer`.
- Each counted hit adds `baseGain * (1 + 0.1 * CurrentCombo)`, clamped to max.
- Events: `OnMeterChanged(float normalized)`, `OnMeterFull()`, `OnUltimateActivated(ElementType)`.
- `bool TryActivateUltimate()`: false if not full; otherwise empties the meter and raises `OnUltimateActivated` with `elementMenu.currentElement` if assigned, else `ComboTracker.LastElement`.
- If `gestureRecognizer` is set, subscribes to `OnGestureRecognized` (OnEnable/OnDisable) and calls `TryActivateUltimate()` on `GestureType.Ultimate`.
- Read-only: `Meter`, `MaxMeter`, `Normalized`, `IsFull`. Methods: `ResetMeter()`, `ApplyMeter(float)`.

### `ComboState` / `ComboStateHolder`
- `[Serializable] struct ComboState { int combo; int maxCombo; float meter; float totalDamage; }`
- `ComboStateHolder.GetState()` / `ApplyState(ComboState)` read/write the tracker and meter (fires their change events). No UI dependency.

### `ComboDebugTester` (test scene only)
Keys via `Keyboard.current`: 1/2/3/4 = Fire/Water/Earth/Air hit from Owner on Enemy (10 dmg); E = hit from Enemy on Owner (must not count); U = `TryActivateUltimate()`; R = reset combo and meter. OnGUI readout shows combo, max combo, meter %, total damage, last element and the last U result.

## Prefab
`Prefabs/Suhaas_CombosUltimates.prefab` now has `ComboTracker`, `UltimateMeter`, `ComboStateHolder`. `owner` is empty; whoever places it must set it (or set `ComboTracker.Owner` from code).

## Test steps
1. Open `Scenes/ComboTest.unity`, press Play (Game view focused).
2. Press 1–4: combo rises, meter rises (hit n adds 5 × (1 + 0.1n)), total damage +10 each. Wait >3s: combo returns to 0 (max combo stays).
3. Press E: nothing changes.
4. Press U before the meter is full: "REFUSED". Keep pressing 1–4 quickly until meter is 100% (about 10 rapid hits), then U: "ACTIVATED", meter drops to 0.
5. Press R: everything resets.

## Known integration issues
- (a) `GestureRecognizer` checks `Low, Chest` (Shield) before `Low, Chest, Up` (Ultimate) and clears the sequence on a match, so the Shield fires after two zones and Ultimate can never fire.
- (b) Daryl's `Health`/`Hurtbox` don't implement `IDamageable`, so `ElementalProjectile` hits on real players won't raise `HitEvent`, and the combo won't count them. (Projectile also only raises the event when the target has `IDamageable`.)

## Notes / guesses
- The meter gain uses the combo **after** the current hit is counted.
- Meter doesn't gain while already full.
- The scene, prefab edits and `.meta` files were written by hand (Unity wasn't open). A headless Unity 6000.5.6f1 import of a copy of the project compiled with no errors.
