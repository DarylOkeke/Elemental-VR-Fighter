# Practice room design

The practice room teaches the same movement and health logic as the arena without needing a second player. It is a separate scene, not a replacement for team combat. Start guided training or skip straight to free practice. The desktop camera is for iteration; keep the tracked camera on in the Quest build.

| Stage | What is unlocked | Pass |
| --- | --- | --- |
| Welcome | Begin and skip only | Player starts the lesson |
| Dash | Directional dash and countdown | Finish a real dash and move at least 0.25 m |
| Read a hit | Dummy, HP bar, test shot | Stand still; one shot hits the body hurtbox and HP falls from 100 to 75 |
| Reset | Reset button | Return to spawn with full HP and no cooldown |
| Dodge drill | Safe practice shot with dash and reset | Dash after the projectile launches and make it miss |
| Free practice | All practice controls | Repeat freely |

## Controls
- Quest: right A starts/fires, left X dashes, right B skips/resets.
- Desktop: H starts/fires, Space dashes, R skips/resets. Use the visible buttons instead if the Game view does not have keyboard focus. Free practice also has WASD and the B hurtbox overlay.

## Evidence checklist
- Tutorial Progression (1): start at Welcome, show the locked controls, then record the staged reveals and instructions.
- Pop-up Content (first tier candidate): record the dash, dummy and reset signs on first reveal. Show their locations, not only the UI text.
- Threshold Content (candidate): actual movement, confirmed damage and a successful reset reveal different controls or stages. Confirm the grader accepts these milestone conditions before tallying.
- Sandbox Content (candidate): the reset unlocks the drill, but its success requires dodging a live shot. Show both separately.
- Error Content (candidate): early dash, early shot, early reset, dash on cooldown, and a second shot during flight are separate checks with recovery guidance. Only count distinct errors actually captured.
- Constant Velocity Motion Scheme and Restart Option: show straight-line travel and real reset in headset. The health readout by itself is not a Resource Content point. No PvP, collision-content, Death, or modality claims from this fixture.

## Headset smoke
Open PracticeArena in the separate Android profile. Confirm tracking and readable signs first. Take one hit and hold on 75 HP, reset, then dodge only after launch. Test the free-practice skip separately after restarting the scene. Do not replace the team scene or publish a practice build as the team game.
