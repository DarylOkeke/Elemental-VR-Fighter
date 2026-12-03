# Practice room design

The practice room teaches the same movement and health logic as the arena without needing a second player. It is a separate scene, not a replacement for team combat. Start guided training or skip straight to free practice. The desktop camera is for iteration; keep the tracked camera on in the Quest build.

| Stage | What is unlocked | Pass |
| --- | --- | --- |
| Welcome | Begin and skip only | Player starts the lesson |
| Dash | Directional dash and countdown | Finish a real dash and move at least 0.25 m |
| Read a hit | Dummy, HP bar, test shot | Stand still; one shot hits the body hurtbox and HP falls from 100 to 75 |
| Heal | One tutorial repair kit | Restore 75 to 100 HP with right grip without moving the rig |
| Dodge drill | Shot, side dash and optional retry | Move sideways out of the live round's path after launch |
| Free practice | All practice controls | Repeat freely |

## Controls
- Quest: left X starts/fires or enters free practice, right A dashes in the left-stick direction (forward at neutral), right grip uses the tutorial kit, and right B skips/resets.
- Desktop: H starts/fires, Space dashes, Left/Right Arrow + Space side-dashes, M uses a kit, and R skips/resets. Use the visible buttons instead if the Game view does not have keyboard focus. Free practice also has WASD and the B hurtbox overlay.

## Evidence checklist
- Tutorial Progression (1): start at Welcome, show the locked controls, then record the staged reveals and instructions.
- Pop-up Content (first tier candidate): record the dash, dummy and repair prompts on first reveal. Show the trigger for each reveal, not only the UI text.
- Threshold Content (candidate): actual movement, confirmed damage and using the tutorial kit reveal different controls or stages. Confirm the grader accepts these milestone conditions before tallying.
- Sandbox Content (candidate): the kit unlocks the drill, but its success requires dodging a live shot. Show both separately.
- Error Content (candidate): early dash, early shot, early reset, dash on cooldown, and a second shot during flight are separate checks with recovery guidance. Only count distinct errors actually captured.
- Constant Velocity Motion Scheme and Restart Option: show straight-line travel and real reset in headset. The health readout by itself is not a Resource Content point. No PvP, collision-content, Death, or modality claims from this fixture.

## Headset smoke
Open PracticeArena in the separate Android profile. Confirm tracking and readable signs first. Take one hit and hold on 75 HP, use a kit without moving, then dodge sideways after launch and show the completion card. Test the free-practice skip separately after restarting the scene. Do not replace the team scene or publish a practice build as the team game.

## Survival drill

After the warm-up or skip, pick **Standard** or **Hard** at the right-side practice console and poke **Start** on Quest, or press **T** for Standard on desktop. If poke is unavailable, hold **left Y for one second** within 1.5 meters of the console for Standard. The rival sidesteps between casts, stops to charge a visible fire ring, and launches a fireball at a fixed direction. The fireball tests a swept sphere against the player's capsule, rather than using the thin tutorial ray. It has a brief aim lead against steady walking but does not home after launch. Hard sends faster fireballs with shorter tells and gaps; both modes use the same 30-second, four-dodge challenge and resources. The guided tutorial and manual practice shot are unchanged. Start with 100 HP, 100 stamina and 30 seconds. A dash spends 40 stamina. Recovery starts one second after the last dash, so early presses can leave you without enough to dodge. To score, dash after launch and move out of the actual shot path. Four dodges clear the trial. Knockout or timeout ends the run and blocks further dash/shot until reset or a new trial. Right B returns to free practice; use the console to start a fresh trial.

- **Resource Content (5 resources, 2 points candidate):** HP, stamina, Ward charge, repair kits and Focus are separate visible resources with defined costs or uses. Show each one changing during real play. Do not count time or dodge progress to reach this tier.
- **Passive Dynamics candidate:** show dash cooldown, stamina recovery, and Ward recovery separately. Verify the statted-prefab prerequisite before scoring.
- **Resource Loss candidate:** take hits until 0 HP during the trial, show that it ends and that dash/shot no longer work. This is not the separate Death story, which requires a destroyed statted instance.
- **Feedback candidates:** begin/dash/reset and starting a run produce visible bursts and spatialized cues. A hit and dash-ready transition give feedback on changes during play. Record the actual audiovisual events before claiming tiers. The first Multimodal Feedback tier needs two verified modalities; the intended pair is spatial sound and a particle burst, not two UI changes.

### Regression list

1. Skip training; free practice dash requires no stamina. Enter the trial and confirm spending, exhaustion, recovery and dash cooldown.
2. Start a trial and stand still: the first resolved hit decreases health by 25 exactly once. Continue to zero and verify terminal behavior.
3. Start a new trial and dodge only after launch; verify scores advance once per resolved shot, never for a hit or a miss without moving. Confirm exactly four dodges clear it.
4. Check timeout or late input, then right B returns to full health with the trial counters reset.
5. Verify the shot warnings, damage cues, readiness cues, and instructional signs are legible and audible in recorded Quest footage. If feedback is missing, do not claim it.

The trial rules are in PracticeTrialStats.cs; PracticeArena.cs owns the scene and inputs, and PracticeFeedback.cs owns sound and particles. No team scenes or team mechanics are changed.

## Survival loadout

Hold left grip on Quest (G on desktop) to raise an open ice Ward. The rim pulses on a real block and stays out of the center of the view. An incoming hit consumes 35 Ward first. It will not spend charge on a miss and a block will not score a dodge. Ward begins regenerating 1.5 seconds after it was spent. Right grip (M) spends one repair kit to restore up to 25 HP; it never spends a kit at full health. A true dodge earns Focus, separate from the count of dodges that wins the trial. Right stick click (Q) trades one Focus for one kit when capacity is available. The four resource meters and HP stay visible during the drill. The timer and dodge count appear only during Survival, with short cues for blocks, dodges and repairs. In free practice, damage is shown on the health meter without a hit caption.

Record a hit followed by a repair, a Ward block with unchanged HP, and a dash that both spends stamina and avoids a live shot. Show Focus rise on the dodge and fall when it buys a kit. Avoid hiding the HUD during these transactions. Verify controller bindings and cue visibility on Quest before claiming any of it. Five pure trial-rule tests (including Ward resource and exchange rules) were run against the compiled test assembly; they do not test hardware or Unity scene behavior.

## Quest practice controls

- In free practice, push the right stick up and aim the right controller at the floor. The green landing ring previews where your tracked head will land. Release to move. No move if the ring was absent, tracking was lost, the spot is blocked, or a trial/dash is active. Keep physical play space clear.
- Click the left stick to toggle comfort mode. A dash briefly dims peripheral vision. Hold left trigger and move the right stick up/down while comfort mode is on to adjust effective height within ±0.45 m; head tracking stays live. Dots are attached to the tracking frame, not the camera, so they should stay steady through a virtual dash and shift with movement of the actual headset.
- At the console on the right side of the room, physically poke **Shot**, **Standard**, **Hard**, **Start**, or **Reset** using the tracked left controller tip. These use the same action rules as the face buttons. Poke is available in free practice, not active scored trials.

Candidates, pending Quest evidence: Teleportation (1), FOV Restriction (1), Height Adjustment (2), Rest-frame Dots (1), Poke Verb Content (three distinct outcomes, 1). Record valid and invalid landing previews, trim in two directions, a dash with and without the vignette, dot behavior through real versus virtual motion, and each poke action. If a Quest control doesn't respond, don't claim its story. The face buttons should still work.

## Target bay and practice record

Skip or finish training and stay out of a scored run to use the target bay. Walk or teleport into reach of the baton rack, hold the right trigger near the handle to pick it up, and pull back between touches. The five target outcomes are bell swing, rail slide, tether rebound, core fracture, and feeding a new rigidbody orb. The three joints are a hinged bell, a one-axis rail plate, and a spring tether. Do not claim a fixed tether displacement if the recording only shows free drift. All are practice-room props; none changes an opponent or teammate’s code.

Record each distinct baton action, including the rail staying on one axis and the bell and tether moving only as constrained. Count 5 Hitbox Verbs (2), 3 constraints (1), and the physics orb Copier (1) only after observing them. The five station prefabs each carry the PracticeStationState component and create their training appearance/physics at runtime. Do not count Prefab Content or collision-script tiers unless their additional conditions are met.

The trophy shelf awards one object each for the first Ward block, first Focus trade, and first completed survival run. Save or Load by poking the right-side console (K and L or the desktop buttons). The save contains trophies and best dodge count only; it does not restore the active run. Record the earned trophies, save, leave/relaunch, then use Load to restore the shelf. Achievement Content (three trophies, 2) and Inter-session Saves (3, requires verified Restart Option) are candidates until this works on Quest.

Feedback now includes a moving eased world cue in addition to the spatial tone and particle burst. At least three distinct modalities must be captured to support the 2-point multimodal tier; a text label or pulse alone is not a modality. When available, desktop with an already-running OpenXR display can use the same tracked-camera path as Android. Otherwise it still opens the flat spectator camera. Use a Quest APK if hosted-device Link is not configured.

## Station stats and first encounters

Bell, Rail, Tether, Core and Feeder are actual prefabs with a visible state component. Named stats: Rings, Swing, Resonance, Rail Travel, Rail Trips, Drive Recovery, Tether Offset, Integrity, Orbs Launched and Refill. Show each claimed value changing, not only its label. Bell resonance, rail drive and feeder refill advance over time on the station component. The core starts at 3 integrity, is destroyed at 0 and has a dedicated silhouette shader. Do not claim Prefab Content (three qualifying interactions per prefab) or the five-collision-scripts tier.

The guided tutorial shows one instruction at a time, advances on a completed action, and leaves its completion card visible until you enter free practice. The first-use signs at teleport access, the left console, the baton rack, the rail, and the feeder are separate from the tutorial.

## Candidate point ledger (not a grade)

| Bundle | Candidate | Evidence needed before claiming |
| --- | ---: | --- |
| Movement and comfort | 6 | Constant Velocity 1, Teleportation 1, FOV Restriction 1, Height Adjustment 2, Rest-frame Dots 1. Verify with real tracked movement. |
| Physical interaction | 5 | At least 3 distinct poke actions 1, 5 held-object strikes 2, 3 working constraints 1, and Copier 1. The optional five-poke tier and controller-velocity mapping are fallback candidates, not included. |
| Simulation | 7 | Five resources 2, eight named stats on actual stations 3, a destroyed core 1, and three passive station dynamics 1. |
| Feedback | 8 | Seven distinct audiovisual confirmations 3, four ambient changes 2, three qualifying modalities 2, and rendered outline shader 1. Capture audio; do not count several cues from one affordance as separate affordances. |
| Learning | 10 | Eight qualifying pop-ups 3, staged tutorial 1, three real unlock thresholds 3, five distinct error catches 2, and experimental sandbox 1. Only count the sideways dodge toward Sandbox, not both Sandbox and a threshold. The 2 Reveal Content points are excluded unless staff accepts the current simultaneous prompt and unlock. |
| Records and recovery | 6 | Visible trophy rewards 2, relaunch and explicit saved-record restore 3, restart from safe spawn 1. |
| Conservative candidate ceiling | 42 | No points assumed from the old MP2B rubric, earlier WIP merge, or a shared task without attribution. Real headset evidence, rule interpretation, and attribution may reduce this. |

For the feedback row, use direct confirmations for Begin, Dash, Manual Shot, Reset, Start Trial, Kit and Focus Trade. For ambient changes, capture the automatic dummy windup, real damage, cooldown reaching ready and trial timeout; do not use the manual shot windup in both rows. Spatial tone, particle burst and the world cue's eased movement are three modalities, not three affordances. 

You can hold right B for a little over one second to leave a lesson and go straight to free practice (Escape on desktop). A point-blank shot is rejected rather than treating a ray that starts inside the hurtbox as a clean miss. The sound cues are spatial and audible across the room, with a softer falloff beyond the lane.

Either poke the Save/Load buttons or use the controller fallback outside a trial: click the right stick for the records panel, X to save, B to load. The right-stick click still trades Focus during a live trial. Only physical pokes count toward Poke Content.

### Headset feedback pass

The practice HUD sits farther out and to the left, so the shot lane stays clear. The hit cue remains immediate. The tutorial uses one short card near eye level instead of placing text behind the dummy. It advances when the action succeeds and holds the final card until the player enters free practice. A missed shot scores only if the player dashes after launch and clears its path laterally. A forward dash alone does not count.

### Practice dummy art

The cyborg, blaster and foam dart are adapted from Kenney's [Animated Characters Protagonists](https://kenney.nl/assets/animated-characters-protagonists) and [Blaster Kit](https://kenney.nl/assets/blaster-kit), both CC0. I use a static pose and simplified materials in the standalone practice room. The shot starts at the blaster's muzzle and keeps the same hurtbox and scoring rules. These assets are not team combat or a story-point claim.

### Second headset feedback pass

Left stick walks and steers the dash; right A triggers the dash, and left X starts the tutorial or calls a shot. Dodge credit measures the dash's own lateral travel, so walking sideways after a forward dash cannot earn it. Right stick up aims a teleport with the right controller and returning to neutral confirms the last valid ring. Holding left trigger in comfort mode uses the right stick for height instead. Health sits above the action and a green rising HP amount with its own tone distinguishes healing from damage.

After completion, X returns to the practice entrance. The center lane stays open, the left bench anchors the physical targets, and the right console groups poke controls and records. The stations become visible when approached rather than appearing over the tutorial. Tracked ghost controllers provide a reference for reaching, poking and aiming.

### Stock controller visual

Uses Unity XR Interaction Toolkit 3.5.1's UniversalController mesh from Starter Assets. The editor imports stock Starter Assets locally. The practice scene mounts the same animated controller prefabs, action maps, and near/far and teleport interactors used in MP2. The stock camera is disabled; the practice origin, health, movement and dash stay in control. The practice floor is a Toolkit Teleportation Area, the console uses the stock poke interactor, and the baton uses XR Grab Interactable. The lightweight prior setup is only a fallback if the stock rig was not imported.

XR Interaction Toolkit copyright © 2026 Unity Technologies. The stock model is used under the [Unity Companion License](https://unity.com/legal/licenses/unity-companion-license).
