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

Flow per threshold: condition met -> `OnThresholdCleared`, `ClearedCount` +1 -> **reveal card** (new content still locked) -> card closes (6 s, or Enter / Space / right grip) -> `OnRevealClosed`, the unlock is applied, `Phase` +1, `OnPhaseChanged` -> **sandbox** starts (`OnSandboxStarted`) -> target state reached -> text + colour flash + procedural chime (`AudioClip.Create`, E5 then A5) + "SANDBOX COMPLETE" banner for 2.5 s with the next goal (`OnSandboxCompleted`, `SandboxesCompleted` +1) -> back to idle, the next threshold is evaluated. No sandbox has a time limit or a penalty (a wrong hit never resets the combo or anything else). Enter skips a sandbox (`OnSandboxSkipped`, not counted as completed).

Reveal card: world-space uGUI canvas built at runtime, 1.1 x 0.42 m, child of the player rig at local (0, 1.6, 2.0) (eye level, 2 m ahead, not head-locked); title + the metaphor line + "Press Enter / Space (right grip) to continue" + a shrinking 6 s timer bar. Texts: ULTIMATE METER ("Every clean hit stokes your inner fire. Fill it, then unleash a finisher."), WATER, EARTH, AIR, CHALLENGE SEQUENCES, as specified.

### Public API
- Read-only: `ClearedCount` (conditions met), `Phase` (unlocks applied, 0..5), `SandboxesCompleted`, `Stage` (`Idle`, `Reveal`, `Sandbox`, `SandboxDone`), `CurrentGoalText`, `IsElementUnlocked(ElementType)` (Fire always true), `IsUltimateUnlocked`, `AreSequencesUnlocked`, `Thresholds`, `ThresholdCount`, `RevealIndex`, `SandboxIndex`, `StageTime`, sandbox display values (`SandboxTitle`, `SandboxInstruction`, `SandboxProgress01`, `SandboxProgressText`, `SandboxMessage`), `LockedHint`, `LockedHintRemaining01`.
- Events: `OnThresholdCleared(int)`, `OnPhaseChanged(int)`, `OnRevealShown(int)`, `OnRevealClosed(int)`, `OnSandboxStarted(int)`, `OnSandboxCompleted(int)`, `OnSandboxSkipped(int)`, `OnLockedAttempt(ThresholdUnlock)`.
- Methods: `ResetProgression()` (back to the start state and zeroes the stats via `ComboResources.ResetAll()`, otherwise the stored peaks would re-clear thresholds at once), `DebugClearNext()`, `NotifyLocked(ThresholdUnlock)`.
- Types (global namespace): `ThresholdDef`, `SandboxDef`, enums `ThresholdCondition`, `ThresholdUnlock`, `SandboxKind`, `ProgressionStage`.

### Keys
Enter / Space (right grip) close the reveal card; Enter skips the sandbox; **K** (debug, listed in the F1 readout only) finishes whatever is showing (close reveal, skip sandbox) and otherwise clears the next threshold at once; **Home** resets the progression. Start state: only Fire, no meter / ultimate, no Water / Earth / Air, only the Fire charge bar, no sequence panel, no chart targets (the dummy is the target).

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
- While paused: `ComboTrainer` ignores every gameplay input (hit keys, W, U, R, E, C, Tab, arrows, F1, thumbstick, VR buttons); `ComboProgression`, `ComboLureSpawner` and `ComboSequenceRunner` do not update; K, Home, Enter / Space / grip, L and M are ignored. The reveal card timer, sandbox stage time and the locked-hint timer use `ComboPause.UnscaledNow`, which does not advance while paused, so the reveal card does not auto-close. Gameplay timers using `Time.time` freeze with the time scale.
- Items (top to bottom, also the Up / Down order): Resume; Restart (tracker, meter, resources, judge stats, runner state, lure spawner, progression back to the start so the music falls to the base layer, score zeroed; closes the menu and shows a "Restarted" message for 1.5 s); Next Chart (like C; while sequences are locked the footer shows "LOCKED - <goal>"); Tolerance slider and its Reset to default button; Show Resources toggle (the F1 debug panel, `ComboTrainer.SetShowDebug`); Quit (first press: "Press again to quit" for 2 s, second press `Application.Quit()` and, in the editor, `EditorApplication.isPlaying = false`).
- Tolerance slider: 0.5 to 2.0 in steps of 0.1, default 1.0, calls `ComboTuning.SetToleranceScale` live. Label "Timing tolerance: 1.0x (Strict <-> Forgiving)"; "Reset to default" sets 1.0. The existing scale already behaves as labelled (the combo / perfect / good windows and the sequence step time limits are multiplied by it, so a higher value is more forgiving); nothing had to change.
- Pointer: no EventSystem. The ray is intersected with the menu canvas plane; the hit is tested against each widget's `RectTransform.rect`. Hover highlights the widget (blue), pressing turns it gold; the laser changes from cyan to gold on hover. In a headset (`XRHMD` present) two controller visuals (capsule + laser) are built under the rig's "Camera Offset" from `devicePosition` / `deviceRotation`; only the right laser points at the menu, and lasers show only while the menu is open.
- There is no Reset Progress button any more: Restart resets everything, and the Home key (handled by `ComboProgression`, listed in the F1 key help) stays as a debug shortcut.
- Menu size: 0.9 m wide, 0.73 m tall (900 x 728 px at scale 0.001), text 36-64 px, high contrast.
- The laptop F1 overlay (`OnGUI`) is drawn at scale 1.0 on a 60% black background, so it covers less of the Game view; the world-space panel used in the headset is unchanged.
- Debug panel (F1) key list now mentions "Esc / Left Y: pause menu".
- Small edits to existing scripts: `ComboTrainer` (pause guards, `SetShowDebug`), `ComboProgression` (pause-aware timers and guards), `ComboLureSpawner` (guards, `ResetState`), `ComboSequenceRunner` (guard), `ComboMusic` (`DuckFactor`, guard on M).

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
- Progression guesses: (1) conditions use peaks (`MaxCombo`, total Perfect hits, total score) rather than the live combo, so a threshold can clear the moment the previous reveal and sandbox finish; (2) `ClearedCount` goes up when the condition is met, `Phase` only when the card closes (that is when the content unlocks), so the pips fill before the content appears; (3) hits, whiffs and the other keys keep working while a reveal card is up (only the new content waits); (4) skipping a sandbox with Enter raises `OnSandboxSkipped` and does not count towards `SandboxesCompleted`; (5) "Perfect hits", "Score" and the peak combo are the ones in `ComboResources` / `ComboTracker`, so R (`ResetAll`) also zeroes them; Home resets them too; (6) sandbox 2 needs the Water hit to directly follow the Fire hit (no other hit between); (7) the reveal timer, sandbox flash and hint use unscaled time; (8) the grip binding is `<XRController>{RightHand}/gripPressed` (untested on a headset); (9) the card, hint and banner were not inspected visually, only through state checks in Play mode. The "missing script (Unknown)" warning that sometimes shows after a recompile did not come from this project's scenes (a scan found none).
- HUD size change: the taller canvas (0.83 m) moved the scene instance to local (-1.3, 0.85, 2.0), yaw -30 (prefab default stays (-1.3, 1.4, 2.0)). Span from the default eye (rig-local (0, 1.6, 0)): y 0.44-1.26, about 20 degrees horizontally, pitch -25 to -7 degrees; every target in both charts is at least 0.9 m clear and none is behind it. The right-stick click binding is `<XRController>{RightHand}/{Primary2DAxisClick}` (untested on a headset). Verified in Play with simulated keys: the list contents, Tab / Shift+Tab / wrap, a completion tick and the focus override on progress/fail/complete. Not looked at on screen.
- The trainer's headset check also uses `InputSystem.GetDevice<XRHMD>()` (presence, not tracking state), same as the fallback below. Verified in Play mode with simulated keys: Right Arrow then 1 sends the hit to target index 1, although target 0 is nearest the camera forward.
- `XRHMD.current` does not exist in this Input System version, so the fallback uses `InputSystem.GetDevice<XRHMD>()`. It checks device presence only (not tracking state), so a briefly untracked real headset doesn't move the rig.
- Verified in Play mode through the Unity tools: charts load, two Fire hits complete "Warm Up" (combo +2, meter +8), `NextChart` loads the Advanced chart, no console errors. Not verified: the HUD's visual layout, keyboard/thumbstick input, aim selection. The HUD may overlap chart targets on the left; adjust its local position if so.
