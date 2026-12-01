# Combos & Ultimate – logic core

All scripts are in the global namespace (`Assets/ElementalFighter/Suhaas/Scripts/`), no asmdef, and use the shared types unchanged. Everything below sits on the `Suhaas_CombosUltimates` prefab (`ComboSystem` in the test scene).

## Scripts

### `ComboTuning`
- Fields: `comboWindow` (3s), `perfectWindow` (1s), `goodWindow` (2s), `toleranceScale` (1.0, range 0.5–2.0; larger = more forgiving).
- Properties: `ScaledComboWindow`, `ScaledPerfectWindow`, `ScaledGoodWindow`, `ToleranceScale`.
- `SetToleranceScale(float)` (clamped; a slider can call this), event `OnChanged`.

### `ComboTracker`
- Fields: `owner`, fallback `comboWindow` (used only if there is no `ComboTuning`).
- Counts a `CombatEvents.OnHit` only if Attacker == owner, a child of owner, or a parent of owner.
- Events: `OnComboChanged(int)`, `OnComboReset(int finalCount)`, `OnHitCounted(HitEvent, HitJudgement)`.
- Read-only: `CurrentCombo`, `MaxCombo`, `TotalDamageDealt`, `LastElement`, `HasHit`, `ComboWindow`.
- Methods: `RegisterWhiff()` (resets an active combo and raises `OnMiss(Whiff)`; no-op without a combo), `ResetCombo()`, `ResetAll()`, `ApplyState(combo, maxCombo, totalDamage)`.
- When the window expires the combo resets (`OnComboReset`) and the judge raises `OnMiss(WindowExpired)`.

### `ComboJudge`
- `enum HitJudgement { Perfect, Good, Late }`, `enum MissReason { WindowExpired, Whiff }`.
- Elapsed time since the previous counted hit of the combo: `<= ScaledPerfectWindow` Perfect, `<= ScaledGoodWindow` Good, else Late. The first hit of a combo is Good.
- Multipliers (serialized): Perfect 1.5, Good 1.0, Late 0.5 – `GetMultiplier(HitJudgement)`.
- Events: `OnJudged(HitJudgement, int combo)`, `OnMiss(MissReason)`.
- Read-only: `LastJudgement`, `HasJudgement`, `PerfectCount`, `GoodCount`, `LateCount`, `MissCount`. `ResetStats()`.

### `UltimateMeter`
- Gain per counted hit = `baseGain × (1 + 0.1 × CurrentCombo) × judgement multiplier`, clamped to `maxMeter`.
- Events: `OnMeterChanged(float normalized)`, `OnMeterFull`, `OnUltimateActivated(ElementType)`.
- `TryActivateUltimate()` as before (element from the optional `ElementSelectionMenu`, else the tracker's `LastElement`); optional `GestureRecognizer` triggers it on `GestureType.Ultimate`.
- `Meter`, `MaxMeter`, `Normalized`, `IsFull`, `ResetMeter()`, `ApplyMeter(float)`.

### `ComboResources` (no UI)
- `enum ResourceId` (13): Combo, MaxCombo, UltimateMeter, DamageDealt, HitsLanded, PerfectHits, ComboMultiplier, Score, UltimatesUsed, FireCharge, WaterCharge, EarthCharge, AirCharge.
- `float Get(ResourceId)`, `string DisplayName(ResourceId)`, `IReadOnlyList<ResourceId> All`, event `OnResourceChanged(ResourceId, float)`, `ResetAll()` (resets tracker, meter, judge stats and its own values), `ApplyScore(float)`.
- Mirrors: Combo, MaxCombo, DamageDealt (tracker); UltimateMeter (meter, in percent 0–100); PerfectHits (judge).
- Owns: HitsLanded; ComboMultiplier = 1 + 0.1 × combo (falls back to 1 when the combo resets); Score += damage × ComboMultiplier × judgement multiplier per counted hit; UltimatesUsed; element charges (+1 per hit of that element, cap 10, decay 0.25/s).

### `ComboState` / `ComboStateHolder`
- `[Serializable] struct ComboState { int combo; int maxCombo; float meter; float totalDamage; float score; }`.
- `ComboStateHolder.GetState()` / `ApplyState(ComboState)` (score is read from / applied to `ComboResources` if present).

### `ComboTrainer` (test scene)
Input actions are created in code and enabled/disabled with the component.
- Keyboard: 1/2/3/4 hit Fire/Water/Earth/Air, W whiff, U ultimate, R reset (`ComboResources.ResetAll`), E enemy hits owner (ignored).
- Controllers: right trigger = hit with the current element, right primary = cycle element, right secondary = whiff, left trigger = ultimate.
- Hits go through `CombatEvents.RaiseHit` with damage 10, attacker = the player rig root, target = the enemy.
- Readout: a world-space TextMeshPro panel (built at runtime, child of the rig, 2 m ahead, 0.9 m to the left so the enemy stays visible, ~eye level − 0.5 m) showing the 13 resources, last judgement, current element, last ultimate result and the key list; the OnGUI version shows the same text in the Editor.

## Tolerance setting
`ComboTuning.toleranceScale` multiplies the combo, perfect and good windows (0.5 = strict, 2.0 = forgiving). Change it in the inspector during Play, or call `SetToleranceScale` from a slider.

## Test steps
1. Open `Scenes/ComboTest.unity` and press Play (Game view focused). The player is the Daryl rig at (0,0,−3); the enemy cube is at (0,1,1).
2. Press 1–4 quickly: combo, multiplier, score, hits, element charge and the meter rise. First hit = Good; hits within 1 s = Perfect (meter gain ×1.5); wait 1–2 s between hits = Good; 2–3 s = Late (×0.5).
3. Wait >3 s: combo returns to 0 and the miss count rises (WindowExpired). Press W during a combo: combo resets (Whiff).
4. Press E: nothing changes.
5. Press U before the meter is full: REFUSED. Build the meter to 100% and press U: ACTIVATED, meter empties, Ultimates Used +1.
6. Press R: everything resets. Set `toleranceScale` on ComboSystem to 2 and repeat step 2 to see the windows widen.
7. With a headset: right trigger hits, right A cycles element, right B whiffs, left trigger fires the ultimate.

## Known integration issues
- (a) `GestureRecognizer` checks `Low, Chest` (Shield) before `Low, Chest, Up` (Ultimate) and clears the sequence on a match, so the Shield fires after two zones and Ultimate can never fire.
- (b) Daryl's `Health`/`Hurtbox` don't implement `IDamageable`, so `ElementalProjectile` hits on real players won't raise `HitEvent`.

## Notes / guesses
- Meter gain uses the combo after the current hit is counted; no gain while already full.
- `UltimateMeter` resource is reported as a percentage.
- `ComboDebugTester` was replaced by `ComboTrainer`.
- The world-space panel is created at runtime. If TextMeshPro Essential Resources are not imported, it builds a font asset from Unity's built-in font.
- Scene, prefab edits and `.meta` files were written by hand.
