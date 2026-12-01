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
- `enum ResourceId` (14): Combo, MaxCombo, UltimateMeter, DamageDealt, HitsLanded, PerfectHits, ComboMultiplier, Score, UltimatesUsed, FireCharge, WaterCharge, EarthCharge, AirCharge, SequencesCompleted.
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

## Combo sequences and charts (Part A)

### New scripts
- `ComboChart.cs`: `ChartData`, `ChartTarget`, `ChartSequence`, `ChartStep` (plain `[Serializable]` classes for `JsonUtility`).
- `ComboTarget` (`IDamageable`): `index`, `label`, `tintRenderer`; `TakeDamage` only flashes; `Select()` / `Deselect()` (brighter tint, 1.3x scale, yellow "> " label); billboarded `TextMesh` label.
- `ComboSequenceRunner` (on `ComboSystem`): serialized `charts` (TextAsset[]), `targetsRoot` (scene object "Targets"), `fallbackTarget` (Enemy_DummyTarget).
  - `LoadChart(int)`, `NextChart()`; destroys the old targets and spawns one sphere per chart target at the position relative to the player rig (`owner.TransformPoint`). A chart with no targets uses the dummy (a `ComboTarget` is added to it at runtime). While a chart has its own targets the dummy is hidden.
  - Each sequence tracks its own progress. A hit matching the next step (element or Any, target index or -1) advances it; a non-matching hit or an expired step resets only that sequence (a non-matching hit that matches step 1 restarts it at step 1). Hits only count when the attacker belongs to the owner.
  - A step's `timeLimit` is the max time since the previous step (step 1 has none), multiplied by `ComboTuning.ToleranceScale`.
  - Events: `OnSequenceProgress(ChartSequence, int stepIndex)` (index of the step just completed), `OnSequenceFailed`, `OnSequenceCompleted`, `OnChartLoaded(ChartData)`, `OnFocusChanged(ChartSequence)` (manual `CycleFocus` only).
  - Read-only: `Chart`, `ChartIndex`, `ActiveSequences` (`SequenceState` list in chart order: `Sequence`, `Progress`, `Completed`), `Targets`, `CompletedCount`, `FocusSequence`; helpers `GetProgress(seq)`, `GetStepTime01(seq)`, `ResetState()` (also clears every `Completed`).
  - `CycleFocus(int dir)`: moves the focused (displayed) sequence, wrapping. Any sequence that progresses, fails or completes takes the focus back; when one hit moves several sequences the furthest along wins (a completion beats progress; ties go to the first in the chart).
  - On completion: `tracker.AddComboBonus(bonusCombo)`, `meter.AddMeter(bonusMeter)`, `CompletedCount++`.
- Added to existing scripts: `ComboTracker.AddComboBonus(int)` and `WindowRemaining01`; `UltimateMeter.AddMeter(float)`; `ComboResources` 14th id `SequencesCompleted` (`ResetAll` also calls `runner.ResetState()`).

### Chart JSON (`Charts/Chart_Basic.json`, `Chart_Advanced.json`)
```
{ "name": "...",
  "targets": [ { "index": 0, "label": "Center", "position": [x, y, z] } ],   // rig-local, z = forward
  "sequences": [ { "name": "...", "bonusCombo": 2, "bonusMeter": 8,
      "steps": [ { "element": "Fire|Water|Earth|Air|Any", "target": -1, "timeLimit": 3.0 } ] } ] }
```
Basic: 4 targets, steps use mostly any target (lengths 2, 2, 3, 3, 4). Advanced: 5 targets, every step names a target (lengths 3, 3, 4, 5, 5, tighter limits).

### Trainer additions
- Hit target (`ResolveTarget`): with **no headset device** (`InputSystem.GetDevice<XRHMD>() == null`) it is always the selected target (arrow keys), never gaze. With a headset it is the `ComboTarget` closest to the head's gaze (under `aimMaxAngle` = 20 degrees), else the selected one, except that a manual selection change (arrow keys or right thumbstick) within the last `selectionHoldSeconds` (2 s) makes the selected target win. Chart loads and R do not count as manual changes.
- Selected highlight (`ComboTarget.Select`): yellow pulsing tint, 1.3x pulsing scale, a camera-facing yellow ring, and a larger label "> 2: Right <" with "HITS GO HERE". The debug readout (F1) shows "Selected target: #2 Right (index 1)" and "Aim: ..." (selected / gaze mode).
- Keys: `Tab` next sequence, `Shift+Tab` previous sequence (VR: right thumbstick click = next), `C` next chart, Left/Right arrows (or right thumbstick left/right) change the selected target, `F1` toggles the debug panel (hidden by default; the OnGUI version follows the same flag), `R` also resets sequence progress and the sequence count.

## Combo HUD (Part B)
- `Prefabs/Suhaas_ComboHUD.prefab`: world-space uGUI canvas (700x620 px at scale 0.0012, about 0.84 x 0.74 m), built-in `LegacyRuntime.ttf`. One instance in `ComboTest`, child of the rig (`Daryl_MovementRig`) at local (-0.85, 1.0, 2.2), yawed -15 degrees (not head-locked).
- Placement (corrected): the HUD root is a `RectTransform`, so `localPosition` was ignored and the instance ended at floor level; position must be set with `anchoredPosition3D`. The prefab default is now local (-1.3, 1.4, 2.0), yaw -30 degrees (head height). The `ComboTest` instance is overridden to local **(-1.3, 0.85, 2.0)** (0.9 before the sequence list made the canvas taller), yaw -30, scale 0.0012, because at head height it hid the Advanced chart's "Left Pillar" (rig-local (-2, 1.5, 3.5)) from the default view. At (-1.3, 0.9, 2.0) every target in both charts clears the HUD by more than 0.9 m and none is behind it (checked from an eye at rig-local (0, 1.6, 0)). Yaw is -30, not +20: a world-space canvas on the player's left must turn its front toward the right (negative yaw); +20 turns it further away (facing dot 0.60 versus 1.00).
- `EditorHeadHeightFallback` (own GameObject in `ComboTest`): editor only. When `InputSystem.GetDevice<XRHMD>()` is null it sets the rig's "Camera Offset" local Y (in `LateUpdate`, after `XROrigin`) so the camera is 1.6 m above the rig: 1.6 minus the camera's own local Y (exactly 1.6 when the camera is untracked at local Y 0; -0.05 here because the Main Camera is serialized at local Y 1.65). With a headset device present it does nothing and restores the original offset if it had changed it.
- `ComboHUD` only reads state: combo number with scale punch on increases, multiplier, combo-window bar, PERFECT/GOOD/LATE popups (gold/white/grey) and a red MISS (0.6 s fade), ultimate bar + percent + "READY - press U / left trigger", four element-charge bars, sequence panel, score and hits.
- Sequence panel layout (canvas now 700 x 690 px, about 0.84 x 0.83 m; everything above y=326 is unchanged):
  - y 334: chart name + "C: next chart    Tab: next sequence".
  - y 360-400: full-width "SEQUENCE COMPLETE" flash strip (moved here so it no longer covers the steps or list).
  - Left column (x 20-380, y 404-): focused sequence name, up to 5 steps with `[X]` / `[>]` / `[ ]` and the step time limit.
  - Right column (x 390-680, y 404-): "SEQUENCES (Tab)" header and up to 6 rows "> Name (steps)" with a status on the right: focused row cyan with "> "; in progress shows "2/3" (gold, cyan if focused); completed since the chart loaded shows a tick (green; the glyph is chosen from what the font can draw: U+2713, else U+221A, else "OK"); idle rows grey. A sequence that is both completed and in progress shows its progress.
  - y 622: step-time bar (full width); y 644: score and hits.
  - The list is rebuilt on `OnChartLoaded` and refreshed (dirty flag, applied in the next `Update`) on `OnSequenceProgress`, `OnSequenceFailed`, `OnSequenceCompleted` and `OnFocusChanged`. More than 6 sequences are not shown (extra rows are not created).
  - The details (steps, step-time bar, flash) always follow `FocusSequence`, including after `Tab`.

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

7. Sequences: with the Basic chart press 1, 1 ("Warm Up" completes: combo +2, meter +8, Sequences Completed 1, HUD flash). Press C for the Advanced chart; use Left/Right to pick a target (highlighted), e.g. 1 on target 1 (Left Pillar), then 2 on Right Pillar, then 4 on Center for "Pillar Cross". Wait past a step's time limit and the sequence resets. F1 shows the debug panel.

## Known integration issues
- (a) `GestureRecognizer` checks `Low, Chest` (Shield) before `Low, Chest, Up` (Ultimate) and clears the sequence on a match, so the Shield fires after two zones and Ultimate can never fire.
- (b) Daryl's `Health`/`Hurtbox` don't implement `IDamageable`, so `ElementalProjectile` hits on real players won't raise `HitEvent`.

## Notes / guesses
- Meter gain uses the combo after the current hit is counted; no gain while already full.
- `UltimateMeter` resource is reported as a percentage.
- `ComboDebugTester` was replaced by `ComboTrainer`.
- The world-space panel is created at runtime. If TextMeshPro Essential Resources are not imported, it builds a font asset from Unity's built-in font.
- Earlier scene/prefab edits and `.meta` files were written by hand; the runner, HUD prefab and scene wiring were done through the Unity editor.
- Guesses: thumbstick binding is `<XRController>{RightHand}/{Primary2DAxis}` (untested on a headset); the runner is added to the `Suhaas_CombosUltimates` prefab so every ComboSystem has it; the dummy is hidden while a chart has its own targets; `AddComboBonus` extends the combo window but is not judged or counted as a hit; the resource list printed in the debug panel now shows 14 entries.
- HUD size change: the taller canvas (0.83 m) moved the scene instance to local (-1.3, 0.85, 2.0), yaw -30 (prefab default stays (-1.3, 1.4, 2.0)). Span from the default eye (rig-local (0, 1.6, 0)): y 0.44-1.26, about 20 degrees horizontally, pitch -25 to -7 degrees; every target in both charts is at least 0.9 m clear and none is behind it. The right-stick click binding is `<XRController>{RightHand}/{Primary2DAxisClick}` (untested on a headset). Verified in Play with simulated keys: the list contents, Tab / Shift+Tab / wrap, a completion tick and the focus override on progress/fail/complete. Not looked at on screen.
- The trainer's headset check also uses `InputSystem.GetDevice<XRHMD>()` (presence, not tracking state), same as the fallback below. Verified in Play mode with simulated keys: Right Arrow then 1 sends the hit to target index 1, although target 0 is nearest the camera forward.
- `XRHMD.current` does not exist in this Input System version, so the fallback uses `InputSystem.GetDevice<XRHMD>()`. It checks device presence only (not tracking state), so a briefly untracked real headset doesn't move the rig.
- Verified in Play mode through the Unity tools: charts load, two Fire hits complete "Warm Up" (combo +2, meter +8), `NextChart` loads the Advanced chart, no console errors. Not verified: the HUD's visual layout, keyboard/thumbstick input, aim selection. The HUD may overlap chart targets on the left; adjust its local position if so.
