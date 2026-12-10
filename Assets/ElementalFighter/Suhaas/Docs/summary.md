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
- Progression keys (Enter / Space / K / Home) are handled by `ComboProgression`, see the Mastery progression section.
- Keys: `Tab` next sequence, `Shift+Tab` previous sequence (VR: right thumbstick click = next), `C` next chart, Left/Right arrows (or right thumbstick left/right) change the selected target, `F1` toggles the debug panel (hidden by default; the OnGUI version follows the same flag), `R` also resets sequence progress and the sequence count.

## Combo HUD (Part B)
- `Prefabs/Suhaas_ComboHUD.prefab`: world-space uGUI canvas (700x620 px at scale 0.0012, about 0.84 x 0.74 m), built-in `LegacyRuntime.ttf`. One instance in `ComboTest`, child of the rig (`Daryl_MovementRig`) at local (-0.85, 1.0, 2.2), yawed -15 degrees (not head-locked).
- Placement (corrected): the HUD root is a `RectTransform`, so `localPosition` was ignored and the instance ended at floor level; position must be set with `anchoredPosition3D`. The prefab default is now local (-1.3, 1.4, 2.0), yaw -30 degrees (head height). The `ComboTest` instance is overridden to local **(-1.3, 0.85, 2.0)** (0.9 before the sequence list made the canvas taller), yaw -30, scale 0.0012, because at head height it hid the Advanced chart's "Left Pillar" (rig-local (-2, 1.5, 3.5)) from the default view. At (-1.3, 0.9, 2.0) every target in both charts clears the HUD by more than 0.9 m and none is behind it (checked from an eye at rig-local (0, 1.6, 0)). Yaw is -30, not +20: a world-space canvas on the player's left must turn its front toward the right (negative yaw); +20 turns it further away (facing dot 0.60 versus 1.00).
- `EditorHeadHeightFallback` (own GameObject in `ComboTest`): editor only. When `InputSystem.GetDevice<XRHMD>()` is null it sets the rig's "Camera Offset" local Y (in `LateUpdate`, after `XROrigin`) so the camera is 1.6 m above the rig: 1.6 minus the camera's own local Y (exactly 1.6 when the camera is untracked at local Y 0; -0.05 here because the Main Camera is serialized at local Y 1.65). With a headset device present it does nothing and restores the original offset if it had changed it.
- `ComboHUD` only reads state: combo number with scale punch on increases, multiplier, combo-window bar, PERFECT/GOOD/LATE popups (gold/white/grey) and a red MISS (0.6 s fade), ultimate bar + percent + "READY - press U / left trigger", four element-charge bars, sequence panel, score and hits.
- Sequence panel layout (this was written for a 700 x 690 canvas; the progression update made the canvas 700 x 900 and shifted every y below by +64, see "HUD additions"):
  - y 334: chart name + "C: next chart    Tab: next sequence".
  - y 360-400: full-width "SEQUENCE COMPLETE" flash strip (moved here so it no longer covers the steps or list).
  - Left column (x 20-380, y 404-): focused sequence name, up to 5 steps with `[X]` / `[>]` / `[ ]` and the step time limit.
  - Right column (x 390-680, y 404-): "SEQUENCES (Tab)" header and up to 6 rows "> Name (steps)" with a status on the right: focused row cyan with "> "; in progress shows "2/3" (gold, cyan if focused); completed since the chart loaded shows a tick (green; the glyph is chosen from what the font can draw: U+2713, else U+221A, else "OK"); idle rows grey. A sequence that is both completed and in progress shows its progress.
  - y 622: step-time bar (full width); y 644: score and hits.
  - The list is rebuilt on `OnChartLoaded` and refreshed (dirty flag, applied in the next `Update`) on `OnSequenceProgress`, `OnSequenceFailed`, `OnSequenceCompleted` and `OnFocusChanged`. More than 6 sequences are not shown (extra rows are not created).
  - The details (steps, step-time bar, flash) always follow `FocusSequence`, including after `Tab`.

## Mastery progression (ComboTest only)

`ComboProgression` lives on a new `Progression` GameObject in `ComboTest`. It is **not** on `Suhaas_CombosUltimates`, so the core system is ungated in any other scene (the hooks below default to "unlocked"; the HUD and trainer show everything when no `ComboProgression` exists).

### Gating hooks in the core scripts (all default to ungated)
- `UltimateMeter.Unlocked` (default true): when false there is no meter gain (hits or `AddMeter`) and `TryActivateUltimate()` refuses. `UltimateMeter.GainMultiplier` (default 1) multiplies gain from counted hits (sandbox 1 sets 3).
- `ComboSequenceRunner.Enabled` (default true): when false it ignores hits, the chart's spawned targets are hidden and the single `Enemy_DummyTarget` stays visible. Event `OnEnabledChanged(bool)`. The trainer then ignores C / Tab / arrow selection and always hits the dummy.
- `ComboTrainer`: a hit with a locked element raises no `HitEvent` (`NotifyLocked` -> HUD "LOCKED - <goal>"); the same for U while the ultimate is locked and for C / Tab while sequences are locked; the controller element cycle skips locked elements.

### Thresholds (data-driven `ThresholdDef[5]`, serialized; defaults are built in code, also restored by `Reset()`)
Cleared strictly in order. Conditions use totals/peaks since the game started and are only evaluated while no reveal or sandbox is showing.

| # | Title | Goal text | Condition (peak/total) | Unlocks | Sandbox (different from the threshold) |
|---|-------|-----------|------------------------|---------|----------------------------------------|
| T1 | Warm Embers | Reach a 5-combo | `MaxCombo >= 5` | Ultimate meter + ultimate | S1 "Stoke the Fire": meter gain x3; success = activate the ultimate (U / left trigger) |
| T2 | Rising Tide | Reach an 8-combo | `MaxCombo >= 8` | Water | S2 "Steam Test": a Fire hit then a Water hit within 3 s |
| T3 | Perfect Form | Land 5 Perfect hits | `PerfectHits >= 5` | Earth | S3 "Stone Stack": 3 Earth hits in a row (another element only restarts the count) |
| T4 | Rising Wind | Score 500 points | `Score >= 500` | Air | S4 "Gust Flurry": 2 Air hits within 1 s |
| T5 | Elemental Harmony | Use all four elements in one combo | all four `ElementType`s counted within one combo (set cleared on `OnComboReset`, latched once reached) | Challenge Sequences (charts, sequence panel, C / Tab) | S5 "First Kata": complete any sequence once |

Flow per threshold: condition met -> `OnThresholdCleared`, `ClearedCount` +1 -> **reveal card** (new content still locked) -> card closes (6 s, or Enter / Space / right B) -> `OnRevealClosed`, the unlock is applied, `Phase` +1, `OnPhaseChanged` -> **sandbox** starts (`OnSandboxStarted`) -> target state reached -> text + colour flash + procedural chime (`AudioClip.Create`, E5 then A5) + "SANDBOX COMPLETE" banner for 2.5 s with the next goal (`OnSandboxCompleted`, `SandboxesCompleted` +1) -> back to idle, the next threshold is evaluated. No sandbox has a time limit or a penalty (a wrong hit never resets the combo or anything else). Enter skips a sandbox (`OnSandboxSkipped`, not counted as completed).

Reveal card: world-space uGUI canvas built at runtime, 1.1 x 0.42 m, child of the player rig at local (0, 1.6, 2.0) (eye level, 2 m ahead, not head-locked); title + the metaphor line + "Enter to continue" / "Right B to continue" (from `ComboHints`) + a shrinking 6 s timer bar. Texts: ULTIMATE METER ("Every clean hit stokes your inner fire. Fill it, then unleash a finisher."), WATER, EARTH, AIR, CHALLENGE SEQUENCES, as specified.

### Public API
- Read-only: `ClearedCount` (conditions met), `Phase` (unlocks applied, 0..5), `SandboxesCompleted`, `Stage` (`Idle`, `Reveal`, `Sandbox`, `SandboxDone`), `CurrentGoalText`, `IsElementUnlocked(ElementType)` (Fire always true), `IsUltimateUnlocked`, `AreSequencesUnlocked`, `Thresholds`, `ThresholdCount`, `RevealIndex`, `SandboxIndex`, `StageTime`, sandbox display values (`SandboxTitle`, `SandboxInstruction`, `SandboxProgress01`, `SandboxProgressText`, `SandboxMessage`), `LockedHint`, `LockedHintRemaining01`.
- Events: `OnThresholdCleared(int)`, `OnPhaseChanged(int)`, `OnRevealShown(int)`, `OnRevealClosed(int)`, `OnSandboxStarted(int)`, `OnSandboxCompleted(int)`, `OnSandboxSkipped(int)`, `OnLockedAttempt(ThresholdUnlock)`.
- Methods: `ResetProgression()` (back to the start state and zeroes the stats via `ComboResources.ResetAll()`, otherwise the stored peaks would re-clear thresholds at once), `DebugClearNext()`, `NotifyLocked(ThresholdUnlock)`.
- Types (global namespace): `ThresholdDef`, `SandboxDef`, enums `ThresholdCondition`, `ThresholdUnlock`, `SandboxKind`, `ProgressionStage`.

### Keys
Enter / Space / right B close the reveal card; Enter / right B skip the sandbox; **K** (debug, listed in the F1 readout only) finishes whatever is showing (close reveal, skip sandbox) and otherwise clears the next threshold at once; **Home** resets the progression. Start state: only Fire, no meter / ultimate, no Water / Earth / Air, only the Fire charge bar, no sequence panel, no chart targets (the dummy is the target).

### HUD additions (prefab canvas now 700 x 900 px, about 0.84 x 1.08 m)
- Top band (y 0-64): "MASTERY n/5", five pips (gold when cleared), "Next goal: ..." (replaced by "ALL MASTERY CLEARED" at 5/5). Everything that used to start at y=0 moved down 64 px.
- Sections are grouped (`UltimateSection`, `ChargeSection_<ELEMENT>`, `SequencePanel`) and hidden / shown from the progression state.
- Bottom: the sandbox banner (title, instruction, progress bar + text, "Enter: skip"; y 754-854), and a full-HUD colour flash overlay. The locked hint is a full-width dark strip (700 x 56 px at y 252, directly under the combo number, drawn over the ultimate row while it shows) with 34 px bold white text "[LOCKED] <goal>" (the tag in red-orange). It shows for `lockedHintSeconds` = 3.5 s, restarts on every locked press (even the same key), flashes orange for 0.15 s on each press (via `ComboProgression.OnLockedAttempt`) and fades over its last quarter second.
- Scene instance: local (-1.3, 0.78, 2.0), yaw -30 (range y 0.24-1.32). Only the Advanced chart's "Left Pillar" line of sight crosses it, clearing the top edge by 0.10 m; every other target is more than 0.4 m off to the side. Prefab default stays (-1.3, 1.4, 2.0).

### Progression test steps
1. Play `ComboTest`. Only the Fire charge bar is shown; press 2, 3, 4, U, C, Tab: nothing is raised and the HUD shows "LOCKED - <goal>".
2. Press 1 five times quickly: the reveal card "ULTIMATE METER" appears and the meter section is still hidden; press Enter: the meter appears and sandbox "Stoke the Fire" starts (x3 gain); fill the meter and press U for the flash, chime and "SANDBOX COMPLETE".
3. Keep going through T2-T5 (8-combo, 5 Perfect hits, 500 score, then 1-2-3-4 in one combo) or press K repeatedly to jump through everything; Home restores the start state.

## Lures (ComboTest only, Part 4B)

Files: `ComboLureSpawner.cs` + `ComboLure.cs` (on the `Progression` object / spawned at runtime), HUD fields in `ComboHUD` (`lureText`, `lureCounterText`, prefab y 862, below the sandbox banner). Nothing is added to the core prefab and no `ComboResources` id was added.

- A lure is a `ComboTarget` subclass (`IDamageable`) with a label "LURE: <name>", a pulsing outline, a 0.3 s fade in, a 0.5 s fade out and a blink in its last 1.5 s. It lives 6 s at one of four fixed rig-local slots, max 1 at a time, at least 8 s between lures (measured from the previous lure's end), and only in `ProgressionStage.Idle` after a settle time of 4 s (never during Reveal or Sandbox; an active lure is removed silently when one starts).
- One type per cleared threshold (`LureTypeFor(i)`, the last type is reused beyond 5); auto spawns cycle through the introduced types, skipping types whose condition is not met:
  1. **Decoy** (T1): gold, glowing. Hit = `RegisterWhiff()` (breaks the combo).
  2. **Greedy Orb** (T2): "+500" label; auto-spawns only at combo >= 2. Hit = `ResetCombo()`, no reward.
  3. **Mirror** (T3): shows the opposite colour (Fire/Water, Earth/Air) of the element the sequence step needs; auto-spawns only while a sequence is in progress. Hit with a non-needed element = `FailActiveSequences()` (new method on `ComboSequenceRunner`); hit with the needed element is harmless.
  4. **Late Bloom** (T4): auto-spawns only when the combo window bar is below 25%. Hit = a real hit with 10% damage.
  5. **Safe Bait** (T5): looks like a Decoy (label differs). Harmless.
- Lure hits go through the trainer: arrow keys / thumbstick / gaze reach them (they are appended to the selectable list; with sequences locked the enemy dummy becomes a selectable slot so a lure can be deselected). The trainer does not raise a `HitEvent` for a lure (no score or meter); the lure's own effect applies.
- Events: `OnLureSpawned(LureType)`, `OnLureTaken(LureType)` (a harmful hit), `OnLureAvoided(LureType)` (expired untouched). Harmless hits (Safe Bait, Mirror with the right element) raise neither. Read-only: `Current`, `AvoidedCount`, `TakenCount`. Home resets the counters.
- HUD: "LURE: <name> 4.2s" (or "LURE: none") and "Lures avoided n / taken m", shown once a threshold is cleared.
- **Key L** (debug): spawns the next type at once (ignores the gap and per-type conditions). Before the first clear it shows the locked-style hint "[LOCKED] Clear a mastery threshold first" (`ComboProgression.NotifyLockedMessage`, event `OnLockedMessage`); during a reveal or sandbox "Finish the reveal / sandbox first".
- Small edits to existing scripts: `ComboTarget` (`labelMesh` protected, `UpdateLabelText` and `TakeDamage` virtual), `ComboSequenceRunner.FailActiveSequences()`, `ComboProgression.NotifyLockedMessage` / `OnLockedMessage`, `ComboTrainer` target list and hit routing, `ComboHUD` lure fields.

## Music (ComboTest only, Part 4B)

File: `ComboMusic.cs` on the `Progression` object. No audio assets: a streaming `AudioClip.Create` with a PCM reader callback generates the sound on the audio thread; an `AudioSource` is added at runtime (2D, loop, ignores listener pause).

- 100 BPM, 4-bar loop, A minor pentatonic (A C D E G). Layers: 0 pad (always), 1 bass pulse (after threshold 1), 2 arpeggio (after 2), 3 percussion (after 3), 4 lead (after 5). Each layer fades in linearly over 1 s when `OnThresholdCleared` fires (and out again on a Home reset).
- Intensity = `CurrentCombo / 12` (rises over 0.7 s, relaxes over 2.5 s after `OnComboReset`): a low-pass opens from about 1.2 kHz to 9.6 kHz, the level lifts, and both pump with the beat.
- A rising pentatonic arpeggio stinger on every threshold clear; a soft low pulse when a lure is taken (`OnLureTaken`). Music keeps playing through reveals and sandboxes. All envelopes ramp from the current level and the master gain is smoothed (about 80 ms), so there are no clicks.
- `MusicVolume` (0..1, default 0.5; public property for a later slider), `IsMuted`, `ToggleMute()`. **Key M** toggles mute.

## Pause menu and pointer (ComboTest only, Part 5A)

Files: `ComboPause.cs`, `ComboPauseMenu.cs`, `ComboPointer.cs`, `ComboMenuWidget.cs` (base), `ComboMenuButton.cs`, `ComboMenuToggle.cs`, `ComboMenuSlider.cs`, `Prefabs/Suhaas_PauseMenu.prefab`. The prefab is instanced once in `ComboTest` as the **Menu** object (it holds `ComboPauseMenu` and `ComboPointer`); the core prefab is untouched. Both components auto-find the tracker, tuning, progression, runner, music, lure spawner and trainer.

### Controls
| Action | Laptop | Headset |
|--------|--------|---------|
| Pause / resume | `Esc` | left Y (`<XRController>{LeftHand}/secondaryButton`) |
| Pointer | mouse (Game view, through the main camera) | right controller laser |
| Click / drag slider | left mouse | right trigger |
| Move highlight | Up / Down | - |
| Slider +/- 5% | Left / Right (hold to repeat) | - |
| Activate highlighted | Enter | - |

### Behaviour
- Opening sets `ComboPause.IsPaused` and `Time.timeScale = 0`, places the menu 1.5 m in front of the head (level, facing the player, re-placed on every open) and ducks the music to 30% (`ComboMusic.DuckFactor`, faded in the synth). Closing restores `timeScale = 1` and the volume.
- While paused: `ComboTrainer` ignores every gameplay input (hit keys, W, U, R, E, C, Tab, arrows, F1, thumbstick, VR buttons); `ComboProgression`, `ComboLureSpawner` and `ComboSequenceRunner` do not update; K, Home, Enter / Space / right B, L and M are ignored. The reveal card timer, sandbox stage time and the locked-hint timer use `ComboPause.UnscaledNow`, which does not advance while paused, so the reveal card does not auto-close. Gameplay timers using `Time.time` freeze with the time scale.
- Items (top to bottom, also the Up / Down order): Resume; Restart (tracker, meter, resources, judge stats, runner state, lure spawner, progression back to the start so the music falls to the base layer, score zeroed; closes the menu and shows a "Restarted" message for 1.5 s); Next Chart (like C; while sequences are locked the footer shows "LOCKED - <goal>"); Tolerance slider and its Reset to default button; Show Resources toggle (the F1 debug panel, `ComboTrainer.SetShowDebug`); Quit (first press: "Press again to quit" for 2 s, second press `Application.Quit()` and, in the editor, `EditorApplication.isPlaying = false`).
- Tolerance slider: 0.5 to 2.0 in steps of 0.1, default 1.0, calls `ComboTuning.SetToleranceScale` live. Label "Timing tolerance: 1.0x (Strict <-> Forgiving)"; "Reset to default" sets 1.0. The existing scale already behaves as labelled (the combo / perfect / good windows and the sequence step time limits are multiplied by it, so a higher value is more forgiving); nothing had to change.
- Pointer: no EventSystem. The ray is intersected with the menu canvas plane; the hit is tested against each widget's `RectTransform.rect`. Hover highlights the widget (blue), pressing turns it gold; the laser changes from cyan to gold on hover. In a headset (`XRHMD` present) two controller visuals (capsule + laser) are built under the rig's "Camera Offset" from `devicePosition` / `deviceRotation`; only the right laser points at the menu, and lasers show only while the menu is open.
- There is no Reset Progress button any more: Restart resets everything, and the Home key (handled by `ComboProgression`, listed in the F1 key help) stays as a debug shortcut.
- Menu size: 0.9 m wide, 0.73 m tall (900 x 728 px at scale 0.001), text 36-64 px, high contrast.
- The laptop F1 overlay (`OnGUI`) is drawn at scale 1.0 on a 60% black background, so it covers less of the Game view; the world-space panel used in the headset is unchanged.
- Debug panel (F1) key list now mentions "Esc / Left Y: pause menu".
- Small edits to existing scripts: `ComboTrainer` (pause guards, `SetShowDebug`), `ComboProgression` (pause-aware timers and guards), `ComboLureSpawner` (guards, `ResetState`), `ComboSequenceRunner` (guard), `ComboMusic` (`DuckFactor`, guard on M).

## Audio, height, settings, controllers and the XR simulator (Part 5B)

Files: `ComboAudio.cs`, `ComboHeightAdjust.cs`, `ComboSettings.cs`, `ComboHints.cs`, `Editor/ComboSimulatorMenu.cs`; the pause menu (`ComboPauseMenu`, `Suhaas_PauseMenu.prefab`) now has two columns (1.5 x 0.72 m, text 32-60 px).

### Audio sliders
- `ComboAudio` (static): `MasterVolume` (default 1.0, = `AudioListener.volume`), `MusicVolume` (0.5, = `ComboMusic.MusicVolume`), `SfxVolume` (0.8), `Changed`, `Apply()`, `ResetAudio()`.
- SFX = everything that is not music: the sandbox chime (`PlayOneShot(chime, SfxVolume)`), the music stingers and the lure-taken pulse (mixed in the synth with their own gain, so they follow Effects, not Music) and the slider test beep. `ComboLureSpawner` and `ComboTarget` play no sounds.
- Menu (right column): "Master volume", "Music volume", "Effects volume", 0-100% in 5% steps with the value in the label; dragging the Effects slider plays a short 880 Hz beep (also on "Reset audio"). One "Reset audio" button restores 100 / 50 / 80.

### Height adjustment
- `ComboHeightAdjust` (on the Menu object, execution order 200): offset -0.5..+0.5 m in 0.05 steps, default 0, added to the local Y of the rig's "Camera Offset" after `EditorHeadHeightFallback` / `XROrigin` have written theirs (it re-adds its offset on top each frame, so the editor fallback stays and the offset adds to it).
- HUD, reveal card, sandbox card, "Restarted" toast and the world readout call `ComboHeightAdjust.Follow(transform)` and move by the same delta, so they stay at the same place relative to the head. The pause menu is re-placed on every open. Lures and chart targets are not moved.
- Menu: slider "Height offset: +0.00 m", buttons "Seated (-0.30)" and "Standing (0)".

### Settings persistence
- `ComboSettings` saves / loads tolerance, master / music / effects volume and height in PlayerPrefs with the prefix `EVF.combo.`. Loaded in `ComboPauseMenu.Start`; saved when a slider is released, when a reset / seated / standing button is used and when the menu closes. Restart never touches them; the only resets are the per-slider reset buttons and "Reset audio".

### Controller map (no keyboard needed in a headset)
| Action | Keyboard | Headset |
|--------|----------|---------|
| Hit | 1-4 | right trigger (element: right A) |
| Ultimate | U | left trigger |
| Choose target | Left / Right | right thumbstick left / right |
| Next sequence | Tab | right thumbstick click |
| Continue (close reveal card, skip sandbox) | Enter / Space (Enter skips) | right B |
| Pause menu | Esc | left Y |
| Menu pointer / click | mouse | right laser / right trigger |
| Next chart, Restart, Show Resources, sliders, Quit | pause menu (C also works) | pause menu |
Debug keys that stay keyboard-only: K, L, M, W (whiff), Home, E. Left X (Daryl's dash) and the grips are not used. The whiff is no longer on right B.
- `ComboHints` defines every input label once (`Headset` = an `XRHMD` device exists): reveal hint "Right B to continue" / "Enter to continue", sandbox hint "Right B = skip" / "Enter = skip", "READY - press left trigger" / "press U", chart line, pause-menu footer ("Right trigger: click    Left Y: close menu" / "Mouse or Up/Down + Enter    Esc: close menu"). `ComboHints.Adapt` rewrites the key names in the authored sandbox texts for a headset.

### XR Device Simulator (local testing aid)
- The sample was imported with `Sample.Import` into `Assets/Samples/XR Interaction Toolkit/3.5.1/XR Device Simulator`. **This folder is local only; do not commit it.** `ComboTest.unity` contains no reference to it.
- Menu item **Tools > Suhaas > Add XR Simulator to open scene** instantiates the simulator prefab with `DontSave` hide flags (works in edit or play mode, never written to the scene). Without the sample it shows a dialog with the import steps.
- Verified in Play mode: the simulator creates `XRSimulatedHMD` and two `XRSimulatedController` devices (usages LeftHand / RightHand), so `ComboHints.Headset` and `ComboPointer.HeadsetMode` turn true, the controller visuals are built, and `devicePosition`, `triggerPressed`, `secondaryButton`, `{Primary2DAxis}` and `{Primary2DAxisClick}` all resolve.
- Simulator controls (XR Device Simulator Controls / XR Device Controller Controls assets): hold Left Shift = move the left controller, hold Space = move the right controller (mouse delta rotates / moves it, WASD / Q E translate), hold the right mouse button = move the head; T / Y / U toggle left / right / body manipulation, Tab cycles devices, Esc stops manipulation, R toggles the mouse transform mode, V resets, H switches hand / controller mode, Backslash toggles cursor lock, X / C / Z constrain an axis. For the controller being manipulated: left mouse button = trigger, G = grip, B = primary button (A / X), N = secondary button (B / Y), WASD = thumbstick (1 / 2 choose which stick), 4 = stick click, M = menu.

## Fixes after the simulator test (placement, head height, stale card)
- **Head height with the XR Device Simulator**: `EditorHeadHeightFallback` now distinguishes a real XRHMD (left alone), no XRHMD (follows the camera, as before) and a simulated XRHMD (layout / type name contains "Simulated"). For a simulated head it latches the offset once, after 10 frames, as 1.6 m minus the head's local Y, so later simulated head movement is not cancelled. `ComboHints`, `ComboPointer` and `ComboTrainer` still treat a simulated HMD as a headset; `ComboHeightAdjust` still adds on top.
- **HUD placement** (prefab default and scene instance): rig-local position (-0.9, 1.5, 1.8), yaw -15 degrees, scale 0.00095 (0.665 x 0.855 m). From the standing 1.6 m eye its corners are at azimuth -35.5..-17.1 and elevation -15.0..+9.4 degrees, so it is fully inside a 16:9 view with a 60 degree vertical FOV (viewport x 0.15-0.35, y 0.23-0.67). It clears the dummy, the reveal card, the sandbox card, every target of both charts and the lure slots. To make room, `Chart_Advanced.json` "Left Pillar" moved from (-2.0, 1.5, 3.5) to (-3.0, 1.5, 3.6) (position only; indices and sequences unchanged), lure slots 0 and 2 became (-0.4, 2.4, 3.4) and (-2.4, 2.8, 3.6), and the F1 world readout now sits at (1.0, 2.3, 2.2) with scale 0.6 (`readoutLocalPosition`, `readoutScale`).
- **Stale reveal card**: a runtime-built `RevealCard` had been saved into `ComboTest.unity` (a scene save ran while the editor was still leaving Play mode), so an always-active card existed next to the real one. It was removed from the scene. As a guard, `ComboProgression.Awake` destroys any `RevealCard` found in the scene, the card is active only while `Stage == Reveal`, and `ComboHUD` does the same for stale `SandboxCard` / `MenuToast` objects.
- **Green bar**: Daryl's "Health HUD" (`Daryl_MovementRig/Camera Offset/Main Camera/Health HUD`, a `HealthBar` slider, fill colour 0.2 / 0.9 / 0.5) is a world-space canvas 1 m in front of the camera and 0.25 m below the view centre. It is not a Suhaas object and was left alone.

## Controller visuals and hints (headset / simulator)
- `ComboPointer` builds two controller visuals under the rig's Camera Offset whenever an XRHMD device exists: a 5 x 3.5 x 14 cm body (left blue, right orange, URP Unlit), a thumbstick sphere, a trigger block and two button spheres. They are visible whenever the controller reports a position (not only with the menu open). The trigger, A / B (left: Y), thumbstick (click or push) part turns yellow while its input is pressed (right: trigger, A, B, stick; left: trigger, Y, stick).
- The right hand always shows a faint 0.4 m laser; with the pause menu open it becomes the full menu laser (cyan, gold on hover) and the left hand gets a short dim stub.
- Floating labels next to each hand, facing the head, with a drop shadow: right "Trigger: hit / A: change element / B: continue / Stick: choose target", left "Trigger: ultimate / Y: menu" (text in `ComboHints.RightHandLabels` / `LeftHandLabels`). They show for the first 40 s after the controllers first appear and whenever the pause menu is open, then fade over 1.2 s. Pause menu toggle "Show controller hints" (`ComboHints.ShowControllerHints`, default on, saved as `EVF.combo.hints`); when off the labels never appear.
- XR Device Simulator default hand poses (from `XRSimulatorUtility`): left (-0.1, -0.05, 0.3), right (0.1, -0.05, 0.3) relative to the simulated head, i.e. 30 cm in front of the face, 10 cm to each side and 5 cm below eye level (the simulator also moves the XROrigin camera Y offset, 1.1176 m here, into the device poses). They are inside the view but very close; push them out with the mouse wheel (see the simulator controls) to see them at arm's length.

## XR simulator: duplicate simulators and the camera under the floor
- **Cause found**: the object added by the menu item carried DontSave hide flags, and such objects (and the simulator's `XRSimulatedHMD` / `XRSimulatedController` devices) survive Play mode transitions in the editor. The next session therefore started with a leftover simulator and leftover simulated devices, and a second "Add" created a second simulator and a second simulated HMD; the camera followed a stale HMD at the origin. Separately, the old fallback latched its offset after 10 frames, which could be computed before the simulated head had a pose. (XRI can also auto-create a simulator at scene load: Project Settings > XR Plug-in Management > XR Interaction Toolkit > "Automatically instantiate simulator prefab"; the diagnostics below show whether that happened.)
- `ComboSimDiagnostics` (`Scripts/`): `Describe()` lists every simulator component (hidden and DontSave ones included) and every device whose layout contains "Simulated", with counts. It is logged once when a simulated HMD first appears (from `EditorHeadHeightFallback`) and on demand with **Tools > Suhaas > Log XR simulator diagnostics**.
- `ComboSimulatorMenu`: only works in Play mode; refuses (and explains why, with the diagnostics) when a simulator component, a simulated HMD or the added object already exists; removes simulated devices that have no simulator; destroys the added object and removes all simulated devices when Play mode starts or ends.
- `EditorHeadHeightFallback`, simulated HMD: no latching. Camera Offset Y = standing height - the simulated HMD's `devicePosition.y`, every LateUpdate. Safety clamp: if the main camera's world Y is below 0.5 m or above 3 m, standing height is restored using the camera's own local height and one warning is logged (with the diagnostics). `ComboHeightAdjust` still adds its offset on top.
- F1 debug panel: new lines "Head: world (x, y, z)  pitch N deg" and "Camera Offset Y: ...  height adj ...".

## Layout audit (headset comfort)
- Tool: `Editor/ComboLayoutAudit.cs`. **Tools > Suhaas > Audit headset layout** prints one table to the Console (also callable as `ComboLayoutAudit.Collect()` / `Run()`); **Tools > Suhaas > Layout audit gizmo** (toggle) draws the 100 degree headset view cone, the 30 degree comfort cone and every audited element (green = PASS, red = WARN, yellow = targets) in the Scene view. It works in edit mode with the standing head at (0, 1.6, 0) in the Daryl rig's local space, looking along +Z, and reads the real scene / prefab values (HUD, cards, menu distance, readout, chart JSON, lure slots, dummy, Daryl's Health HUD).
- Rules (per element: distance, centre and corner azimuth / elevation, angular size): readable things 1.0-3.0 m (D); HUD and readouts inside 35 degrees horizontally and -25..+15 vertically (V); reveal card, sandbox banner, pause menu and locked hint centred within 15 degrees of straight ahead (C); angular overlap with any other panel or gameplay target, as a percentage of the smaller one (O); nothing closer than 0.6 m or fully hidden behind a nearer panel (N); the hands rest zone (0.3 m ahead, 0.3 m below the eyes) not covered (H).
- By design (not compared with other elements, marked PASS*): the controller hint labels (they follow the hands, 0.37 m away) and the pause menu (modal, the game is paused while it is open). The reveal card and sandbox banner share one place because they are never visible together; the lures (one at a time) and the two charts (one loaded at a time) are likewise exclusive.
- Before (23 WARN):
```
Element | dist m | centre az/el | az range | el range | size | verdict | checks
Combo HUD panel | 2.01 | -27/-3 | -35..-17 | -15..9 | 18x24 | WARN | V (az -35.5), O 100% locked strip (inside the HUD)
Sandbox banner | 2.05 | 0/-13 | -14..14 | -17..-8 | 28x9 | WARN | O 100% Health HUD
Locked hint strip | 2.01 | -27/2 | -35..-17 | 1..3 | 18x2 | WARN | C (27 deg off axis)
Reveal card | 2.00 | 0/0 | -15..15 | -6..6 | 31x12 | WARN | O: covers the dummy (-6..-1 deg)
Pause menu (as placed) | 1.50 | 0/0 | -27..27 | -12..12 | 53x24 | WARN | O: dummy, targets, cards
World readout (F1) | 2.52 | 24/16 | 15..33 | 7..25 | 18x18 | WARN | V (el 25)
Health HUD (Daryl) | 1.02 | 0/-11 | -13..13 | -13..-9 | 25x4 | WARN | O: sandbox banner
Dummy target | 4.04 | 0/-9 | -7..7 | -15..-1 | 15x14 | WARN | O: pause menu, Health HUD
Basic: Center / Right / Far / Low | | 7/-3, 27/-5, 10/2, 0/-14 | | | | WARN x4 | O: menu, Far inside the card band, Low under the banner
Advanced: Left / Center / Right / High / Low Back | | -40/-1, 6/-6, 27/-1, 11/5, 2/-9 | | | | WARN x5 | O: menu, High in the card band
Lure slots 0..3 | | -7/13, 37/-8, -34/16, 29/5 | | | | WARN x4 | O: slot 0 in the card band, slot 3 under the readout
(23 WARNs in total; the controller hint labels also reported overlaps with everything, but they follow the hands by design.)
```
- After (0 WARN):
```
Element | dist m | centre az/el | az range | el range | size | verdict
Combo HUD panel | 1.99 | -25/-3 | -34..-16 | -14..9 | 18x23 | PASS
Sandbox banner | 2.02 | 0/9 | -14..14 | 4..13 | 28x9 | PASS (never shown with the reveal card)
Locked hint strip | 2.00 | 0/1 | -10..10 | 0..2 | 20x2 | PASS
Reveal card | 2.02 | 0/9 | -15..15 | 2..14 | 31x11 | PASS (never shown with the sandbox banner)
Pause menu (as placed) | 1.50 | 0/0 | -27..27 | -12..12 | 53x24 | PASS* (modal)
World readout (F1) | 2.49 | 25/8 | 18..31 | 2..14 | 13x12 | PASS
Controller hints L / R | 0.37 | -35/0, 35/0 | | | 36x26 | PASS* (follow the hands)
Health HUD (Daryl) | 1.02 | 0/-11 | -13..13 | -13..-9 | 25x4 | PASS (not changed)
Dummy target | 7.52 | 0/-5 | -4..4 | -8..-1 | 8x8 | PASS
Basic: Center | 3.57 | 11/-3 | 8..15 | -6..0 | 6x6 | PASS
Basic: Right | 3.37 | 27/-5 | 23..30 | -8..-2 | 7x7 | PASS
Basic: Far | 5.04 | 17/-3 | 15..20 | -5..-1 | 5x5 | PASS
Basic: Low | 3.05 | 20/-13 | 16..24 | -17..-9 | 8x7 | PASS
Advanced: Left Pillar | 4.69 | -40/-1 | -42..-37 | -4..1 | 5x5 | PASS
Advanced: Center | 3.07 | 11/-4 | 8..15 | -7..0 | 8x7 | PASS
Advanced: Right Pillar | 3.94 | 27/-1 | 24..30 | -4..1 | 6x6 | PASS
Advanced: High | 5.36 | -23/14 | -25..-20 | 12..16 | 4x4 | PASS
Advanced: Low Back | 5.41 | 21/-9 | 19..23 | -11..-6 | 4x4 | PASS
Lure slots 0 / 1 / 2 / 3 | 4.0 / 4.2 / 4.5 / 5.6 | -25/20, 37/-8, -34/16, 35/-10 | | | 4-7 | PASS x4
```
- What moved: HUD to local (-0.85, 1.5, 1.8), yaw -15, scale 0.0009; the locked hint strip (still a child of the HUD prefab, counter-transformed) to the centre of the view, world (0, 1.63, 2.0), scale 0.001; reveal card and sandbox banner to (0, 1.9, 2.0); F1 readout to (1.04, 1.95, 2.24) at scale 0.43; the dummy from rig-local z 4 to 7.5 (clear of Daryl's head-locked health bar and the central UI band); chart targets (Basic: Center (0.7, 1.4, 3.5), Far (1.5, 1.35, 4.8), Low (1.0, 0.9, 2.8); Advanced: Left Pillar (-3.0, 1.5, 3.6), Center (0.6, 1.4, 3.0), High (-2.0, 2.9, 4.8), Low Back (1.9, 0.8, 5.0)); lure slots (-1.6, 3.0, 3.4), (2.5, 1.0, 3.3), (-2.4, 2.8, 3.6), (3.2, 0.6, 4.5). Code defaults for the reveal card, sandbox banner, readout and lure slots were updated to match.
- Not fixable by placement: Daryl's Health HUD is head-locked 1 m ahead and 0.25 m below the view centre (elevation -13..-9); it was left alone and the dummy and targets were moved clear of it. The reveal card and banner sizes are set in code, so their angular size (31 x 11 and 28 x 9 degrees) is fixed.

## Levels and door (Part 6A)

Files: `ComboSession.cs`, `ComboLevelController.cs` (also holds `ComboLevelDef`), `ComboLevelLoader.cs`, `ComboFade.cs`, `ComboDoor.cs`, `Prefabs/Suhaas_Door.prefab` (+ `Prefabs/Materials/`), `Editor/ComboLevelBuilder.cs` (Tools > Suhaas > Build level scenes and door; rebuilds the three scenes from the current `ComboTest.unity`). `ComboTest.unity` and `Suhaas_CombosUltimates` are unchanged; without a `ComboLevelController` in the scene everything behaves as before.

### Scenes (`Scenes/`)
| Scene | Look | Goal (thresholds cleared in total) | Targets / lures | Theme |
|-------|------|------------------------------------|-----------------|-------|
| `Level1_Embers` | dark red floor and background, 6 emissive orange braziers with point lights | 2 | dummy only (chart not used), lures off | Fire and the ultimate |
| `Level2_Tides` | teal floor and background, translucent pool disc and blue pillars | 4 | dummy + Basic chart (appears once sequences unlock, not reached in this level), lures on | Water and Earth |
| `Level3_Storm` | dark violet / grey, ring of 9 tall pillars with emissive lightning strips and floor streaks | 5 **and** 1 sequence completed | dummy + Advanced chart, lures on | Air and sequences |

Each is a copy of ComboTest (Daryl rig, combo system, HUD, menu, trainer, progression, music, lures) with a new floor material, camera background, ambient light and fog, a `LevelProps` object, one `Door` instance and one `Level` object (`ComboLevelController`). Props are far to the sides and behind (none in front of the HUD, dummy, targets, door or hands). Music: `ComboMusic` does not expose tempo or root note (100 BPM is fixed in the synth), so the per-level 100 / 110 / 120 BPM was skipped; all levels play the existing 100 BPM music.

### Session carry-over (`ComboSession`, static)
- `CurrentLevel`, `ClearedCount` (thresholds already cleared when the current level starts: 0, 2, 4), `Pending`, `CourseComplete`, per-level `ComboLevelStats` (time, score, hits, perfect hits, max combo, ultimates used, sequences, meter % left, lures taken / avoided) stored when a level completes (`GetLevelStats(n)`), cumulative `TotalScore / TotalHits / TotalPerfectHits / TotalUltimatesUsed / TotalSequencesCompleted / TotalTime` (sum of the stored stats, so a restart never double-counts), `Reset()`. Reset on every start by `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]`.
- A scene opened directly in the editor (no loader) starts at its own level with the implied carry-over (Level 2: 2 thresholds cleared, Level 3: 4) and empty stats, so any level can be tested alone.
- `ComboProgression.StartFromCleared(n)`: applies the first n unlocks, phase and gating silently (no cards, no sandboxes, `OnPhaseChanged` raised so the music layers follow). Game stats (combo peak, perfect hits, score) are not carried: they start at zero in every scene, so the remaining thresholds are measured within the level.

### Level controller
- Start: session state, `StartFromCleared`, chart (`chartIndex`), lures on / off, fade in 0.4 s, intro card 3 s ("LEVEL 1 - EMBERS", theme line, "Goal: clear 2 mastery goals", level 3 adds "Goal: complete 1 sequence"). The card is a world-space canvas, 1.1 x 0.42 m at rig-local (0, 1.9, 2.0): the reveal card's place and size; it is hidden while a reveal / sandbox is showing.
- Complete when `ClearedCount >= goal`, `Stage == Idle` and (level 3) a sequence was completed in the level. Then: stats frozen into `ComboSession`, `OnLevelCompleted(stats)`, "LEVEL COMPLETE" card 2.5 s, door opens.
- HUD (`ComboHUD`): two 17 px lines in the free top-right corner of the mastery band, "LEVEL 1/3 EMBERS" and "Goals 1/2" (level 3 counts the sequence as a sixth goal); the panel size is unchanged; hidden without a level controller.
- Pause menu: Restart reloads the current level from its starting state (session as before the level, settings kept); footer line "Level 2/3 - Tides" under the existing footer.

### Door (`ComboDoor`, `Suhaas_Door.prefab`)
1.2 x 2.2 m opening with trim, two sliding panels, a status light, a sign and a 2.6 m wide wall behind it, placed as a scene root at rig-local (4.6, 0, 5.5) (azimuth 40, 7 m from the head, front facing the player; see the audit for why it is not at 3.2 / 30 degrees).
- **LOCKED**: red light, red "LOCKED" sign, small grey hint "Clear the level goals to open". Hover or click shows the HUD "[LOCKED] Clear N more mastery goals to open the door" (level 3 also mentions the sequence); nothing else happens.
- **OPEN** (set by the controller): green pulsing light, "NEXT LEVEL" ("FINISH" on level 3), panels slide open over 1 s, a three-note chime through `ComboAudio.SfxVolume`, a green glow quad and a green point light in the doorway.
- **HOVER** on an open door: brighter glow and light, hint above it "Point and press the trigger" (headset) / "Click or press Enter" (laptop, `ComboHints.DoorHint`).
- **USE**: headset = ray from the right controller (`devicePosition` / `deviceRotation`, transformed by the camera's parent) + right trigger, within 8 m; laptop = mouse ray through `Camera.main` + left button, or Enter when the door is open and the progression stage was idle this frame and the last (so the Enter that skips a sandbox never also uses the door). Ignored while `ComboPause.IsPaused` or a load is running.
- Level 1 -> `Level2_Tides`, level 2 -> `Level3_Storm`, level 3 -> placeholder "COURSE COMPLETE" card and the sign changes to "PLAY AGAIN"; using it again resets the course to level 1 (the score screen comes in part 6B).
- Loading (`ComboLevelLoader`): 0.4 s fade to black out and in (`ComboFade`: a quad 0.4 m in front of `Camera.main`, UI/Default shader, always on top; works in a headset). Editor: `EditorSceneManager.LoadSceneInPlayMode(path)`, no Build Settings needed. Player build: `SceneManager.LoadScene(name)`.

### Keys
**J** (debug) completes the current level at once (clears the remaining thresholds through `DebugClearNext`, skips reveals and sandboxes; for level 3 the sequence requirement is waived). **Home** in a level scene resets the whole course to level 1 (`ComboSession.Reset` + load level 1); in ComboTest it still resets the progression. Enter / left click / right trigger use the open door. The F1 key help lists J, Home and the door.

### At integration
- **Add `Level1_Embers`, `Level2_Tides`, `Level3_Storm` to Build Settings** (File > Build Profiles / Build Settings). Not done here (`EditorBuildSettings.asset` untouched). A build loads by scene name, the editor by asset path (`ComboLevelLoader.SceneFolder`).
- The level scenes are copies of ComboTest: re-run Tools > Suhaas > Build level scenes and door after changing ComboTest to refresh them (it overwrites the three scenes).
- Settings (tolerance, volumes, height) persist across levels through PlayerPrefs / statics.

### Layout audit with the door and banners (0 WARN)
The audit now includes "Level intro / complete banner", "Door (frame + sign)" and "Door hint (hover)". First run (door at rig-local 4.0, 5.5): 6 WARN: door and its hint overlapped lure slots 1 and 3 (100%), the advanced "Right Pillar" target (3%) and the F1 readout (19%). Moving the door to (4.6, 0, 5.5) fixed the target and readout overlaps. The lure slots sit at azimuth 33..40, elevation -13..-5, which the 12 degree wide door covers at any usable distance, and lure slots cannot be moved here, so the audit does not compare the door with the lure slots (lures are one at a time, transient and 2.5+ m in front of the door).
```
Element | dist m | centre az/el | az range | el range | size | verdict
Combo HUD panel | 1.99 | -25/-3 | -34..-16 | -14..9 | 18x23 | PASS
Sandbox banner | 2.02 | 0/9 | -14..14 | 4..13 | 28x9 | PASS
Locked hint strip | 2.00 | 0/1 | -10..10 | 0..2 | 20x2 | PASS
Reveal card | 2.02 | 0/9 | -15..15 | 2..14 | 31x11 | PASS
Level intro / complete banner | 2.02 | 0/9 | -15..15 | 2..14 | 31x11 | PASS (same place as the reveal card, never shown together)
Pause menu (as placed) | 1.50 | 0/0 | -27..27 | -12..12 | 53x24 | PASS*
World readout (F1) | 2.49 | 25/8 | 18..31 | 2..14 | 13x12 | PASS
Door (frame + sign) | 6.98 | 40/-2 | 34..46 | -13..9 | 11x22 | PASS
Door hint (hover) | 7.11 | 40/11 | 32..48 | 10..12 | 16x2 | PASS
Controller hints L / R, Health HUD, dummy, both charts, lure slots | unchanged | | | | | PASS
```
Verified in Play: level 1 -> J -> door open ("NEXT LEVEL") -> loader -> level 2 (2 cleared, Water unlocked, stats of level 1 stored) -> level 3 (4 cleared, Air unlocked, Advanced chart, J cleared threshold 5, door "FINISH") -> Restart reloaded level 3 fresh; no console errors. Not verified: visuals on screen, door input with a headset or the mouse / Enter path (code only), the COURSE COMPLETE / PLAY AGAIN path.

## Objectives, rank, liquidation and score screen (Part 6B)

Files: `ComboRanking.cs` (`ComboObjective`, `ObjectiveResult`, `ComboRank`, `ComboLiquidation`), `ComboScoreScreen.cs`; extended: `ComboSession` (`ComboLevelStats`), `ComboLevelController`, `ComboDoor`, `ComboHUD`, `ComboResources.ClearCharges`, `ComboProgression.AllFourSeen`, `ComboHints`, `ComboTrainer` (F1 help, creates the score screen), `ComboLureSpawner` / `ComboProgression` (idle while the card is open), `Editor/ComboLayoutAudit`, `Editor/ComboLevelBuilder` (writes the objectives; Tools > Suhaas > Apply default objectives to level scenes).

### Bonus objectives (data: `ComboLevelController.objectives`, 4 per level, 25 points each, 100 per level; separate from the mastery goals that open the door)
| Level | Objectives |
|-------|------------|
| 1 Embers | Finish in under 90 s (active time); Land 6 Perfect hits; Reach a 10-combo; Use the ultimate at least once |
| 2 Tides | Finish in under 120 s; Take no more than 1 lure; Reach a 12-combo; Use all four elements in one combo (`ComboProgression.AllFourSeen`) |
| 3 Storm | Finish in under 150 s; Complete 2 sequences; Land 8 Perfect hits; Take no more than 1 lure |
Each objective = label, stat (`ObjectiveStat`), comparison (`AtLeast` / `AtMost` / `LessThan`), target, points, value label; the score screen shows tick / cross, "Perfect hits 7/6" and the points. They are listed in small text under the goals on the level intro card (inside the existing 1.1 x 0.42 m card). An empty list falls back to the defaults in code.

### Stats (`ComboLevelStats`, stored at completion in `ComboSession`)
Added: `activeSeconds` (play time without pauses, reveal cards, sandboxes and after completion), `chargesLeft[4]`, `allFourSeen`, `objectives[]`, `objectivePoints`, `scoreFactor`, `rankPoints`, `rank`, `liquidationBonus`, `LevelTotal` (= score + objective points + liquidation bonus). Existing: time, score, hits, perfect hits, max combo, ultimates, sequences, meter left, lures taken / avoided. Meter and charges are re-read when the score screen opens (what the bars show is what gets liquidated).

### Rank
Rank points = objective points (0-100) + score factor (level score / 500, capped, 0-10 points), capped at 100. The factor is what makes B reachable (objective points only come in steps of 25). S >= 90, A >= 75, B >= 55, C >= 35, D otherwise (S gold, A green, B blue, C orange, D red). So 4 objectives = S, 3 = A, 2 = B or C (50 + factor 5 or more), 1 = D. Course rank = average of the three level rank points (a level not played counts 0), same thresholds. Best rank per level: `ComboSession.BestRank(level)`, session only (kept across course resets, lost when the editor / game restarts; persisting comes later).

### Liquidation
Meter left x 10 per percent point (62% = 620); each element charge left x 25 per charge point (Fire 3.5 = 88); the remaining combo window is not used. Bonus = sum, rounded per line. After the tally `UltimateMeter.ResetMeter()` and `ComboResources.ClearCharges()` run and the HUD shows a "LIQUIDATED" flash (1.6 s) on the ultimate bar and the charge bars (`ComboScoreScreen.OnLiquidated`). The cumulative `ComboSession.TotalScore` is now the sum of `LevelTotal` (level score + objective points + liquidation); `TotalLevelScore`, `TotalObjectivePoints`, `TotalLiquidation`, `CourseRankPoints`, `CourseRank` are also available.

### Score screen flow
Level complete -> stats frozen, `OnLevelCompleted` -> "LEVEL COMPLETE" card 2.5 s -> score card (once no reveal / sandbox shows) -> player dismisses it -> `OnScoreScreenClosed` -> the door opens ("NEXT LEVEL"; "PLAY AGAIN" on level 3). Card: 1.2 x 0.75 m, 36-50 px text (140-190 px rank), gold border, at rig-local (0, 1.7, 2.2), modal (progression and lures idle while it is open, the pause menu still works and freezes the animation). Layout: title "LEVEL 1 - EMBERS COMPLETE"; left column objectives (tick / cross, label, value and points); right column liquidation lines (Meter, Fire, Water, Earth, Air), "Liquidation bonus", the rank letter with "Rank points / Best"; below "Score + Objectives + Liquidation", "LEVEL TOTAL", footer hint.
Timeline: objectives appear every 0.35 s (ding for a pass, buzz for a miss), then each liquidation line counts up over 0.6 s (0.2 s when 0) with 55 ms tick blips whose pitch rises, the bonus total, the level total (0.6 s), then the rank stamp (scale punch 2.6x -> 1x) with a whoosh and a short fanfare for S (4 notes) and A (3 notes); the leftovers are consumed when the lines finish. All sounds are procedural and play at `ComboAudio.SfxVolume`. **Enter / right B** fast-forwards to the end state, pressing it again continues.
Level 3: after its level page, Enter shows the course summary (three level ranks with totals, course total score, average rank points, big course rank stamp); closing it opens the door with "PLAY AGAIN", which resets the course to level 1 (replaces the 6A "COURSE COMPLETE" placeholder). A level not played (a scene opened directly) shows "not played" and counts 0 in the course rank.

### Debug keys
**J** completes the level (clears the thresholds, waives the level 3 sequence) and the score screen follows with the real, possibly empty stats (time objectives still pass, so zero stats give 25 points = D on level 1; on level 2 the lure objective also passes = C). **F5** opens a preview with sample S-rank numbers (levels 1-3, then the course page); it logs "DEBUG PREVIEW", never changes `ComboSession` and consumes nothing. F1 help lists F5 and "Enter: skip the tally". Works in ComboTest too (the trainer creates the score screen).

### Session only / not done
Best ranks and all stats live in static `ComboSession` (no persistence). Hits still register behind the score card (the tally uses the stats frozen at completion plus the meter / charges read when the card opens). The 6A pillar and pool props of level 2 were moved to the left edge because a translucent pillar drew over the HUD.

### Layout audit with the score card (0 WARN)
New row: `Score card (modal) | 2.20 | 0/3 | -15..15 | -7..12 | 31x19 | PASS*` (inside the 35 degree cone: V ok, C ok, modal so not compared with other elements). All other rows are unchanged from the Part 6A table.

## Level intro card (readable, holds the game)

- The intro card stays until **Enter / right B** (failsafe auto-close after 20 s of non-menu time, `introFailsafeSeconds`). A thin countdown bar at its bottom shows the failsafe; the hint reads "Enter to start" / "Right B to start" (`ComboHints.StartHint`; "to close" when reopened).
- While it is open `ComboPause.SetHold(true)` freezes the game: `Time.timeScale` 0, trainer input ignored, active play time not running, combo window, music and lures idle. The pause menu still works (`ComboPause.MenuOpen`); time spent in the menu does not use up the failsafe.
- Text is 36 px or more at 0.001 scale, one bonus objective per line; the card is 1.1 x 0.47 m at rig-local (0, 1.92, 2) (`ComboLevelController.CardLocalPosition / CardPixels`, also read by the audit). Layout audit: 0 WARN.
- Pause menu: **Show level goals** (beside Next chart, level scenes only) closes the menu and reopens the same card; the timer is not restarted. Refused with a footer message during the score screen, a reveal or a sandbox.
- "LEVEL COMPLETE" banner: still 2.5 s, but Enter / right B skips it; it never blocks the score screen (the score screen opens right after the skip).
- `ComboPause` now has two sources: menu (`Set`) and intro hold (`SetHold`); `IsPaused` is true for either, `MenuOpen` only for the menu.

## Pause menu layout (rebuilt)

- Layout is computed in code (`ComboPauseMenu.ApplyLayout`, run on every open): fixed rows, 12 px gaps, so rows cannot overlap whatever is shown or hidden ("Show level goals" exists only in level scenes and simply adds a row). The prefab is unchanged; code sets the canvas size and every row.
- Panel **1500 x 860 px at 0.001 = 1.5 x 0.86 m** (was 1.5 x 0.72). All text 32 px or more (buttons 36, title 60, footers 32); rows 64 px (buttons / toggles), labels 40, sliders 52, small buttons 56; slider tracks stretch with their row.
- Left column (top to bottom): Resume, Restart, Next Chart, Show level goals (levels only), Show Resources, Show controller hints, Quit. Right column: Master, Music, Effects volume, Reset audio, Tolerance slider + Reset to default, Height offset slider, Seated / Standing. Keyboard Up / Down follows this order (left column, then right). Footer hint and the level footer ("Level 2/3 - Tides") sit at the bottom.
- Placement: 1.5 m in front of the head, centred horizontally, raised by `verticalOffset` = 0.22 m, so the bottom edge is at about -7 degrees, above Daryl's head-locked Health HUD bar (about -13..-9 degrees). No Daryl files touched.
- Audit (`Tools > Suhaas > Audit headset layout`): "Pause menu (as placed) | 1.52 m | az -27..27 | el -7.1..21.2 | PASS*", 0 WARN in Level1, Level2 and Level3 (the audit reads `ComboPauseMenu.PanelPixels`). The tolerance label is now "Tolerance: 1.5x (strict <-> forgiving)" to fit.

## Show Resources (F1) readouts: one at a time

- `ComboHints.Headset` (an XRHMD device exists: real headset or XR Device Simulator) decides. **No headset (laptop):** only the OnGUI overlay (top-left of the Game view) with the 14 resources, the debug lines and the full key-help block. **Headset:** only the world panel; the OnGUI overlay is skipped. Checked every frame, so a simulator that starts later is picked up. The pause menu "Show Resources" toggle and F1 drive the same flag.
- World panel (`ComboTrainer.WorldPanelPosition / WorldPanelSize`): 0.70 x 0.50 m at rig-local (1.0, 1.95, 2.3), TextMeshPro 0.42 (about 3 cm letters, 0.05 m line pitch), dark semi-transparent background (render queue before the text). Left column: Combo, Max combo, Ultimate %, Damage, Hits, Perfect, Multiplier; right column: Score, Ultimates, Fire, Water, Earth, Air, Sequences; one gold progression line "Mastery 2/5 | Idle". No key help, no head / aim debug lines (those stay in the OnGUI overlay).
- Placement: right of the stage cards, above the targets, left of the door hint. Audit: `World readout (F1, headset) | 2.53 m | az 15.8..30.4 | el 2.1..14.1 | PASS`, 0 WARN in ComboTest and the three levels (the old `readoutLocalPosition` / `readoutScale` fields are unused and kept only so the scenes stay valid).

## Achievements and highlights (Part 7A)

Files: `ComboAchievementData.cs`, `ComboAchievements.cs`, `ComboHighlights.cs` (with `ComboHighlightData`), `ComboToasts.cs`, `ComboCollectionsPanel.cs`, `ComboUiKit.cs`; extended: `ComboSession` (state + events), `ComboPauseMenu` (two buttons, panel routing), `ComboMenuWidget.Setup`, `ComboPointer.ArrowNavigation`, `ComboScoreScreen` (extra lines), `ComboLevelController` (`ActiveSeconds`, `CardVisible`), `ComboTrainer` (creates everything, F1 help), `Editor/ComboLayoutAudit`. Everything is created at runtime by `ComboAchievements.Ensure()` (called from `ComboTrainer.Awake`; the components go on the level / progression object or their own object), so no scene was edited. Only existing events are used; no gameplay or judging change.

### Achievements (live state: `ComboSession.Achievements`, JsonUtility-friendly `ComboAchievementData`: id, title, description, goal, progress, unlocked, unlockSessionTime, unlockLevel, unlockLevelName, mask)
| # | Title | Rule | Goal |
|---|-------|------|------|
| 1 | First Spark | first counted hit | 1 |
| 2 | On Fire | best combo reached (OnComboChanged) | 10 |
| 3 | Elementalist | most different elements in one combo (OnHitCounted) | 4 |
| 4 | Pinpoint | Perfect hits, running total across levels | 15 |
| 5 | Finisher | OnUltimateActivated | 1 |
| 6 | Trial Master | levels completed (OnLevelCompleted, J counts too) | 3 |
Progress text e.g. "Perfect hits 7/15". Survives level changes (static); cleared by `ComboSession.Reset()` (Home / a scene opened directly), kept by a level restart.

### Highlights (`ComboSession.Highlights`: newest 30, `ComboHighlightData`: type, title, detail, level, levelName, activeSeconds, sessionTime, comboLength, element, judgement, sequence, weight)
| Type | Trigger |
|------|---------|
| Combo Peak | a combo of 5+ ended (OnComboReset), every one is logged |
| Perfect Streak | 3 Perfect hits in a row (a non-Perfect hit or the end of the combo breaks it) |
| Four Elements | all four elements used in one combo (once per combo) |
| Full-Meter Finisher | OnUltimateActivated (the meter only fires at 100%, so every ultimate qualifies; combo recorded) |
| Sequence Clear | OnSequenceCompleted (name and time since its first step) |
| Cool Head | OnLureAvoided while the combo is 5 or higher |
| Comeback | combo back to 5 within 5 s after losing a combo of 5+ |
Best slot per level (`ComboSession.BestHighlight(level)`) = highest weight (Full-Meter 90, Four Elements 80, Sequence 70, Comeback 60, Combo Peak 40 + length, Perfect Streak 30, Cool Head 20). A level restart (`PrepareLevel`) drops the highlights of that level and later ones; `Reset()` clears everything.

### Toasts and panels
- Toasts (`ComboToasts`): achievement 0.7 x 0.14 m at rig-local (0, 2.05, 2.1), gold border, primitive trophy, title 44 px + description 36 px, chime; highlight 0.66 x 0.14 m at (0, 1.9, 2.1), magenta border, coloured block, "HIGHLIGHT!" tag + title + detail (32-38 px), blip. One queue, one toast at a time, 0.2 s in, 3 s, 0.4 s out, all at the SFX volume. They wait (queue kept, visible toast paused) while the pause menu / intro hold, the intro / banner / reveal / sandbox cards, the score card or a viewer panel is open, so they never overlap those in space.
- Viewer (`ComboCollectionsPanel`): pause menu buttons "Achievements" and "Highlights" (one shared row of the left column). Modal card 1.2 x 0.75 m at (0, 1.7, 2.2), text 32 px and more. Achievements: six rows (trophy or "?" lock, title, description, progress bar + "Perfect hits 7/15", unlock level), header "ACHIEVEMENTS 3/6". Highlights: newest first, 8 rows (type block, title, detail, level, time), header "HIGHLIGHTS 12", scroll with Up / Down / Page keys, mouse wheel, thumbstick or the arrow buttons. Close button, Esc / left Y or right B go back to the menu (the game stays paused).
- Score screen: one line "Highlights N - best title" and "Trophy: name" / "Trophies: N new" (achievements unlocked in that level), in free space of the existing card.
- Pause menu: left column is Resume, Restart, Next Chart, (Show level goals), Show Resources, Show controller hints, [Achievements | Highlights], Quit; keyboard order top to bottom, then the right column. Layout still computed in code, 0 overlaps.

### Debug keys
F6 sample achievement + highlight toast (nothing recorded), F7 dumps both lists to the Console; both listed in the F1 help.

### What a Saves step would persist
`ComboSession.Achievements` (array of `ComboAchievementData`) and the highlights list (`ComboHighlightData`, newest 30). Highlight counts per level and the best slots can be rebuilt from the list. Currently session only.

### Audit
`Achievement toast | 2.15 m | az -9.5..9.5 | el 10.1..13.7 | PASS`, `Highlight toast | 2.12 m | az -8.9..8.9 | el 6.2..9.9 | PASS`, `Achievements / Highlights panel (modal) | 2.20 m | az -15.3..15.3 | el -6.9..11.8 | PASS*`; 0 WARN in ComboTest and the three levels. The toasts share the "stage" group with the cards (never visible together, enforced at runtime).

## Inter-session saves (Part 7B)

Files: `ComboSave.cs` (static `ComboSave`, `ComboSaveData`, `ComboLevelBest`, `ComboSettingsData`, hidden `ComboSaveDriver`), `ComboStartCard.cs`, `ComboSavedTag.cs`, `Editor/ComboSaveMenu.cs`; changed: `ComboSession` (bests, highest level, `ApplySave` / `FillSave` / `EraseProgress`), `ComboSettings` (now stored in the save), `ComboHints.ShowControllerHints`, `ComboLevelController` (start card first, autosave on score screen close), `ComboPauseMenu` (footer line, blocked while the start card is open), `ComboPointer.Highlight`, `ComboHighlightData.session`, `ComboLayoutAudit`, `ComboTrainer` (F1 help).

### Save file
`Application.persistentDataPath/evf_combo_save.json` (JsonUtility, works on Quest without permissions; in the editor on Windows: `%USERPROFILE%/AppData/LocalLow/<company>/<product>/`). Fields: `version` (1), `savedAtUtc`, `sessionCount`, `totalPlaySeconds`, `highestLevelReached` (1..3), `courseClearedCount` (mastery thresholds cleared when the next level starts: 0 / 2 / 4), `cumulativeScore` (lifetime sum of every finished level's total, replays included), `levels[3]` (`bestRank` -1..4, `rankLetter`, `bestRankPoints`, `bestScore`, `bestActiveSeconds`, `objectivesMet[4]`), `achievements[]` (`ComboAchievementData`, merged by id with the default six), `highlights[]` (newest 30, with the `session` number they were recorded in), `settings` (`tolerance`, `master`, `music`, `sfx`, `height`, `showControllerHints`, `hasValues`, `migratedPrefs`).

### Safe writing and loading
Write `evf_combo_save.tmp`, read it back and verify it parses, then `File.Replace(tmp, json, bak)` (fallback copy / move where Replace is missing), so `evf_combo_save.bak` is always the previous good file. All IO is in try / catch with a `[ComboSave]` warning. Load: no file -> new save (a lone .bak is restored); unreadable, empty or unknown version -> copy to `.corrupt`, try the .bak, else new save. A bad file is never overwritten before a successful read, and a failed write leaves the old file untouched.

### Autosave
`ComboSave.RequestSave(reason)` only marks the save dirty; the driver writes at most once per second and never while `ComboLevelLoader.Loading`. Triggers: a finished level (stats recorded) and the score screen closing, an achievement unlocking, a settings slider released (and the other settings changes), session start (sessionCount + 1), `OnApplicationPause(true)` (Quest sleep), focus loss and quit (these write at once). A small green "Saved" tag shows for 1.5 s (low centre, 0.3 x 0.07 m, `ComboSavedTag`, not for pause / focus / quit); the pause menu footer has "Saved 3 min ago - session 4".

### What loads
`ComboSave` loads before the first scene (BeforeSceneLoad) and calls `ComboSession.ApplySave` (bests, highest level, lifetime score, achievements, highlights) and `ComboSettings` (audio, height; tolerance when the scene's `ComboTuning` exists; hints). Old PlayerPrefs values (`EVF.combo.*`) are copied once if the save has no settings, then `migratedPrefs` is set and PlayerPrefs are not used any more (the old keys are left in place, unused).

### Start card
`ComboStartCard`: once per session in the first level scene when the save has progress (highest level > 1, any achievement, any best rank). 1.0 x 0.54 m at 2.1 m, modal, game held, the level intro card waits for it. "Welcome back - Level 2: Tides", "Best ranks: L1 A, L2 -, L3 -", "Achievements 3/6". Continue loads the highest level through `ComboLevelLoader.Load` (carry-over prepared); New game shows "Erase your save?" with Yes / No (No is highlighted, Esc / right B = No); Yes calls `ComboSave.Erase()` (progress, bests, achievements, highlights and files deleted, settings kept, new empty file written) and `LoadCourseStart()`. Mouse, Up / Down + Enter and the headset laser work. No progress -> no card.

### Home vs New game
Home / a scene opened directly / a level restart only reset the run (`ComboSession.Reset` / `PrepareLevel`); achievements, bests, settings and saved highlights stay. A restart removes only the highlights recorded in the current session for that level and later ones. Only New game (and Tools > Suhaas > Delete save file) erases.

### Keys and menus
F8: logs path, size and last save time and shows a "Saved to ..." line (laptop only, OnGUI); listed in F1. Tools > Suhaas > Open save folder / Delete save file / Log save file.

### Audit
`Start card (modal) | 2.10 m | az -13..13 | el -5..10 | PASS*`, `Saved tag | 2.21 m | az -4..4 | el -19..-18 | PASS`; 0 WARN in ComboTest and the three levels.

### How to test
Play a level to the end (J, Enter, Enter) and look at the JSON via Tools > Suhaas > Log save file. Press Play again in a level scene: the Welcome back card appears. Corrupt the .json by hand: the console warns and the .bak is used. Delete the save to start new.

## Expressive dummy face (Part 8)

Files: `ComboFace.cs` (`FaceExpression` struct, `FaceExpressionId`, `FaceMaterials`, `ComboFace`), `ComboFaceSpawner.cs`, `Editor/ComboFaceBuilder.cs`, `Prefabs/Suhaas_DummyFace.prefab` (+ `Prefabs/Materials/Face_*.mat`, unlit URP); changed: `ComboAchievements.Ensure` (adds the spawner), `ComboTrainer` (F1: "Face: <name>" line and the F9 help line), `ComboLayoutAudit`. Nothing under Giovanni / Daryl and no scene was edited: `ComboFaceSpawner` finds `DummyTarget` at start and instantiates the prefab as its child (editor: the prefab asset; player build or missing prefab: the same hierarchy built in code).

### The face
Primitives and LineRenderers only: dark outline + squashed-sphere head plate (1.4 x 0.9 m, plate colour = tint), a neck cylinder to the dummy cube, two eyes (white sphere, dark pupil, squashed by `eyeOpen`; drawn happy-arc / X marks as 5-7 point lines), two brows (capsules with their own angle and height), a 17-point mouth LineRenderer (smile / frown / flat / open "O" / wobble / smirk skew), a sweat drop (sphere + 45 degree cube). One `FaceExpression` struct (eyeOpenL/R, eyeSize, pupilScale, browAngleL/R, browHeightL/R, mouthCurve, mouthOpen, mouthWidth, mouthSkew, mouthWobble, shake, bounce, sweat, mark, tint) lerps to the target with `1 - exp(-dt / 0.14)`. Idle life: blink every 2-5 s (0.14 s), pupils follow the camera within +-0.07 m, breathing bob, yaw-only billboard. Placed 1.35 m above the dummy centre (head plate y 1.9..2.8, cube untouched). Reactions are driven only by existing events; if the tracker, meter, lure spawner or level controller is missing (ComboTest) that trigger is skipped. Time is scaled time, so the face freezes while paused. It hides while a stage card is up (intro, reveal, sandbox, score, start card) because those cards sit in the same part of the view.

### Expressions (11)
Neutral, Smug (one brow up, lazy eyes, smirk), Ouch (small wince, warm tint), Big Pain (eyes squeezed, mouth open, red, shake), Worried (brows up and together, frown, sweat), Terrified (huge eyes, tiny pupils, wobbling mouth, shake, sweat, pale green), Nervous (sweat, wobbly smile), Shock (wide eyes, round open mouth), Laugh (closed happy arcs, big open grin, bounce), Defeated (X eyes, drooping mouth, grey), Sly (quick one-brow look for a spawned lure).

### Triggers
| Event | Expression | Duration | Priority |
|---|---|---|---|
| level complete (`OnLevelCompleted`) | Defeated | held (new scene / course reset clears it) | 100 |
| ultimate activated | Shock + gasp | 1.0 s | 80 |
| hit, Perfect | Big Pain + grunt, tint flash by element | 0.7 s | 70 |
| lure taken | Laugh + chuckle | 1.2 s | 60 |
| hit, Good | Ouch | 0.45 s | 50 |
| hit, Late | Ouch | 0.3 s | 45 |
| combo >= 10 | Terrified | while it lasts | 40 (held) |
| combo >= 5 | Worried | while it lasts | 35 (held) |
| level start (face created with a level controller) / combo reset after 3+ | Smug | 1.5 s / 1.2 s | 30 |
| lure spawned | Sly | 0.6 s | 25 |
| ultimate meter full, not used | Nervous | held | 20 |
A timed reaction replaces the current one only if its priority is equal or higher; the face shows whichever of the timed and held reactions has the higher priority. Element tint flash: Fire orange, Water blue, Earth brown, Air white (decays in 0.25 s). Sounds: short procedural grunt / chuckle / gasp through `ComboAudio.SfxVolume` x 0.45.

### Readability (standing head (0, 1.6, 0), dummy 7.5 m away in all four scenes)
Plate 1.4 m wide: 2 x atan(0.7 / 7.5) = 10.7 degrees; with the outline (1.5 m) the audit measures az -6..6 = 11 degrees, el 2..9. Same numbers in ComboTest, Level1, Level2 and Level3 (identical dummy placement). The 8 degree requirement needs 1.05 m; the face is 1.4 m.

### Debug and test
F9 cycles every expression (a floating name label under the face while previewing; after the last one it switches off); F1 panel shows "Face: <name>" (PREVIEW while F9 is on). Tools > Suhaas > Build dummy face prefab rebuilds the prefab. To test: play a level, Enter to start, hit with 1-4 (Ouch / Big Pain), J (Defeated), L (lure), F9 for the list.

### Audit
`Dummy face | 7.54 m | az -6..6 | el 2..9 | PASS` (group "stage": it hides while a stage card is shown); 0 WARN in all four scenes.

## Accessibility (Part 9)

Three settings in one object, `Scripts/ComboAccessibility.cs` (`ComboAccessibility.HighContrast`, `.TextSize`, `.SimplifiedText`, event `Changed`). They are saved in `ComboSettingsData` (`highContrast`, `textSizeIndex`, `simplifiedText`; an old save loads with the defaults off / Normal / off) and loaded by `ComboSettings`. Every UI subscribes to `Changed` and refreshes live. Pause menu > **Accessibility** opens a modal panel (`ComboAccessibilityPanel`, 1.2 x 0.64 m at 1.6 m from the head, about 41 degrees wide; labels 44 px, buttons 100 px tall, 16 px gaps; zoom capped at 1.25 so it stays in the cone): High contrast toggle, three text-size buttons, Simplified text toggle, Close. Mouse, keyboard (Up/Down + Enter, Left/Right on the size row) and the laser work; Esc / right B go back to the menu. **F10** cycles contrast, then size, then simple text (video prep); the state shows in the F1 panel and the F1 help.

### What each option changes
- **High contrast:** panels near-black, alpha 1; text white or yellow; ~4 px yellow/cyan borders; bars yellow on a black track; popups and toasts white on a black strip; element names get letters ("F Fire") so colour is never the only cue; door sign/light/hint, F1 world panel and laptop overlay go black/white/yellow. 3D objects are unchanged.
- **Text size** Normal 1.0 / Large 1.25 / Extra large 1.5: modal and multi-column cards (score, start, achievements, accessibility, pause menu, saved tag) zoom as a whole and are kept inside the comfort cone (top edge <= 14.5 deg). Single-column stage cards (reveal, sandbox, level, toasts) keep their width and grow taller (`ComboCard` Flow). The HUD zooms to at most 1.07x and its text takes the rest. The F1 headset readout keeps its panel size and shows fewer rows (7/5/4).
- **Simplified text:** `ComboText.T(id)` returns the simple string; short sentences, plain words, numbers kept.

### Theme roles (`ComboThemeTag`, `ComboTheme.cs`)
| Role | Normal | High contrast |
|---|---|---|
| PanelBackground | as built | black, alpha 1 |
| PanelBorder | as built | yellow, thick |
| Text | as built | white |
| Accent | gold/blue | yellow |
| Warning | red | yellow on black |
| BarFill / BarTrack | as built | yellow / black |

`ComboTheme.TagTree(root)` tags every Graphic/Text in a built UI (role guessed from name and colour); prefab UI (HUD, pause menu) is tagged on enable. Add a UI: build it with `ComboUiKit`, call `ComboUiKit.Finish(card, Zoom|Flow, fitCone)`.

### Strings (`Scripts/ComboText.cs`)
Flat table of `id, normal, simple`. Add a string: add a triple, read it with `ComboText.T("id")` (or `F` with format args), and refresh in the owner's `Changed` handler.

### Audit (Tools > Suhaas > Audit headset layout (all text sizes))
ComboTest scene: Normal 0 WARN, Large 0 WARN, Extra large 0 WARN (after the HUD cap 1.07, strip lift and the strip waiting while a stage card shows). Level1_Embers, Level2_Tides and Level3_Storm: 0 WARN at all three sizes (the door hint wraps to two lines and rises at Large/XL). Note: the Flow card growth used by the audit is a conservative upper bound.

### Limits
Modal panel bottoms can touch Daryl's Health HUD at Extra large (top edge is kept in the cone instead). The HUD zoom is capped. Readout rows are trimmed at Large/XL. The dummy face outline is not thicker in high contrast.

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
- Progression guesses: (1) conditions use peaks (`MaxCombo`, total Perfect hits, total score) rather than the live combo, so a threshold can clear the moment the previous reveal and sandbox finish; (2) `ClearedCount` goes up when the condition is met, `Phase` only when the card closes (that is when the content unlocks), so the pips fill before the content appears; (3) hits, whiffs and the other keys keep working while a reveal card is up (only the new content waits); (4) skipping a sandbox with Enter raises `OnSandboxSkipped` and does not count towards `SandboxesCompleted`; (5) "Perfect hits", "Score" and the peak combo are the ones in `ComboResources` / `ComboTracker`, so R (`ResetAll`) also zeroes them; Home resets them too; (6) sandbox 2 needs the Water hit to directly follow the Fire hit (no other hit between); (7) the reveal timer, sandbox flash and hint use unscaled time; (8) the grip binding was replaced by right B (`<XRController>{RightHand}/secondaryButton`), see Part 5B; (9) the card, hint and banner were not inspected visually, only through state checks in Play mode. The "missing script (Unknown)" warning that sometimes shows after a recompile did not come from this project's scenes (a scan found none).
- HUD size change: the taller canvas (0.83 m) moved the scene instance to local (-1.3, 0.85, 2.0), yaw -30 (prefab default stays (-1.3, 1.4, 2.0)). Span from the default eye (rig-local (0, 1.6, 0)): y 0.44-1.26, about 20 degrees horizontally, pitch -25 to -7 degrees; every target in both charts is at least 0.9 m clear and none is behind it. The right-stick click binding is `<XRController>{RightHand}/{Primary2DAxisClick}` (untested on a headset). Verified in Play with simulated keys: the list contents, Tab / Shift+Tab / wrap, a completion tick and the focus override on progress/fail/complete. Not looked at on screen.
- The trainer's headset check also uses `InputSystem.GetDevice<XRHMD>()` (presence, not tracking state), same as the fallback below. Verified in Play mode with simulated keys: Right Arrow then 1 sends the hit to target index 1, although target 0 is nearest the camera forward.
- `XRHMD.current` does not exist in this Input System version, so the fallback uses `InputSystem.GetDevice<XRHMD>()`. It checks device presence only (not tracking state), so a briefly untracked real headset doesn't move the rig.
- Verified in Play mode through the Unity tools: charts load, two Fire hits complete "Warm Up" (combo +2, meter +8), `NextChart` loads the Advanced chart, no console errors. Not verified: the HUD's visual layout, keyboard/thumbstick input, aim selection. The HUD may overlap chart targets on the left; adjust its local position if so.


## ElementalArena integration

Runtime-only: no scene is edited. Files: `Scripts/ComboGameBootstrap.cs`, `ComboMatchSync.cs`, `ComboUltimateWatcher.cs`, `ComboArenaDebug.cs` (editor / development build only), `Resources/Suhaas_ComboHUD.prefab`, plus two small additions below.

**What happens.** In the scene named `ElementalArena` (not `GameScene`) the bootstrap waits up to 10 s for `LocalRigReferences.Instance` (it also hooks `sceneLoaded`, because `AfterSceneLoad` only fires for the first scene and the arena is loaded later from the lobby). Then:
- **A `ComboTracker` already exists** (the arena contains a `Suhaas_CombosUltimates` prefab instance): it is **adopted**. `Owner` is set to the rig root if it is null or something else (so the benders' `RaiseHit` with `transform.root` counts). `ComboSequenceRunner.Enabled` is set to false: hits are ignored and its chart targets are hidden. Only the runner's own objects are hidden (`ComboTarget_*` spheres and the `Targets` root it creates at runtime, and only if the root holds nothing else); a scene object it uses as a target (e.g. a fallback dummy) is left alone and reported in the console. The runner spawns its targets in its own `Start()`, so the bootstrap re-hides them for up to ~2 s until the chart has loaded. `ComboMatchSync` and `ComboUltimateWatcher` are added to that object if missing. A `ComboLureSpawner`, if one existed, would be left alone with a warning (the arena has none).
- **No `ComboTracker`**: `Suhaas_ComboGame` is created as before (`ComboTuning`, `ComboJudge`, `ComboTracker` with `Owner` = rig root, `UltimateMeter`, `ComboResources`, `ComboStateHolder`, plus the sync and watcher). No runner, trainer, progression, lures, pause menu, level controller, door, faces or music.

**HUD placement.** If there is no `ComboHUD` yet, `Resources.Load("Suhaas_ComboHUD")` is instantiated as `ComboHUD` under the rig root with the pose it has in `ComboTest`: anchored position (-0.85, 1.5), local z 1.8, yaw -15 degrees (quaternion y -0.1305), scale 0.0009, centre anchors and pivot. `Resources/Suhaas_ComboHUD.prefab` is a **copy** of `Prefabs/Suhaas_ComboHUD.prefab` (new GUID); if the HUD prefab is changed, copy it again. Without a `ComboProgression`, lures or sandboxes the HUD already hides those parts; `ComboHUD` now also hides the sequence panel when there is no `ComboSequenceRunner` or its `Enabled` is false (progression only ever sets `Enabled` to `AreSequencesUnlocked`, which the old check already used, so `ComboTest` and the level scenes are unchanged).

**Match sync.** `ComboMatchSync` polls `MatchManager.Instance.State`. The HUD is shown in every state except `MatchOver` (always when there is no `MatchManager`), so it can be tried alone in `Waiting`; it is hidden by disabling its `Canvas` components, not by deactivating it. Entering `Countdown` calls `ComboResources.ResetAll()` (combo, meter, judge stats, score, charges; without a `ComboResources` it resets the tracker and meter).

**Ultimate watcher.** `ComboUltimateWatcher` polls `UltimateState.IsAnyUltimateActive`. When it turns true it calls the new `UltimateMeter.NotifyUltimateUsed(UltimateState.ActiveElement)`, which empties the meter and raises `OnUltimateActivated`. The meter still fills only from combo hits. Display only: it gates nothing, and no code here changes the `enabled` flag of any bender or ultimate controller. Ultimates are **not gated** by the meter yet; Giovanni's double trigger press fires them whether or not the meter is full.

**Debug keys** (`UNITY_EDITOR || DEVELOPMENT_BUILD`): F3 or Digit8 raises one `CombatEvents.RaiseHit` from the rig (a throwaway target, elements cycle Fire/Water/Earth/Air); F4 or Digit9 fills the meter (8 and 9 are for keyboards where the F-keys are media keys). Each press logs `[Suhaas] debug hit` / `[Suhaas] debug meter full` with the resulting combo and meter value, so you can see in the Console that the key arrived.

**Untested** (no Unity editor was available; only `dotnet build` of the project's generated `Assembly-CSharp.csproj` plus the four new files was run, and it succeeded):
- Nothing has run in Play mode: adoption timing against the runner's `Start()`, that no target sphere ever shows (a frame or two is possible if the runner spawns after the first hide), the HUD pose and look in the arena, how the HUD looks with the sequence panel hidden (it may leave empty space), and the F3/F4 keys.
- Real benders counting through `transform.root`, the match state transitions against Photon, and the watcher during a real ultimate.
- The HUD still says "ready - press U / left trigger" when the meter is full; the arena's ultimates use a double trigger press.
- If the existing `Suhaas_CombosUltimates` object is inactive in the scene the HUD cannot find it (a warning is logged).
- `Resources/` puts the HUD prefab in every build.

**Arena timing and HUD follow (latest).** When the bootstrap adopts or creates the system in `ElementalArena` it calls `ComboTuning.SetToleranceScale(2.0)` (`ComboGameBootstrap.ArenaToleranceScale`) because orb attacks are slow: combo window 6 s, Perfect 2 s, Good 4 s (assuming the tuning's base values 3 / 1 / 2 s; the console logs the real ones). It only touches the `ComboTuning` of the arena's own combo system, so the Combo Trials scenes are unchanged. If the adopted object also has a `ComboPauseMenu`, its `ComboSettings.Load` would overwrite this with the saved tolerance (the arena has none today). The compact HUD now follows the head (`HudHeadFollower` in `ComboGameBootstrap`): about 0.25 s smoothing into the head's yaw frame, 1.7 m away, 32 degrees left, 14 degrees below eye level, facing the head with no roll; the angular boxes of the HUD, MatchHUD and Daryl's Health HUD are written in that class and checked once at runtime. The debug panel (`ComboArenaDebug`) now also prints the score and stats rows (active state, text, rect against the panel).
