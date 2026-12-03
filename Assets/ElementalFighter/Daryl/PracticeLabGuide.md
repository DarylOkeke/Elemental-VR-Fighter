# Practice lab handoff

The original draft stays on `daryl/practice-reset-hud` (draft PR #4). Use this separate follow-up branch for the checks below. Main is not the practice demo. On a Windows lab workstation, clone to its local drive rather than an EWS network folder:

```powershell
git clone --single-branch --branch daryl/survival-countdown https://github.com/DarylOkeke/Elemental-VR-Fighter.git Elemental-Practice-Lab
cd Elemental-Practice-Lab
git rev-parse --short HEAD
New-Item -ItemType File .elemental-lab
```

Open the cloned folder in Unity Hub with **6000.5.6f1**. In Editor, open `Assets/ElementalFighter/Daryl/PracticeArena.unity`. For Quest Link, connect inside the headset before Play. Check that the world stays steady as you turn and the welcome card says X/B, not H/R. If Windows still picks the desktop camera, stop Play and try the Practice Arena component's Force Headset override. In the flat Game view, begin with H, dash with Space, fire with H, heal with M, then use Left/Right Arrow + Space during a live shot.

For a standalone Quest build: switch this clone to Android with Android Build Support, SDK, NDK and JDK available. Check Android OpenXR, Meta Quest Support and a Touch profile. With 4 GiB or more local disk free (more is better), choose **Elemental > Lab > Build private Quest practice APK**. The helper packages only PracticeArena, uses IL2CPP/ARM64 and a private debug package, restores the project settings it temporarily changes, and writes the APK to the neighboring LabBuild folder. If the menu is unavailable, use a separate Android Build Profile with **PracticeArena only**, IL2CPP and ARM64. The default scene list is not the practice scene. Install to an authorized test headset; do not publish or submit this private APK as a team release.

## Go/no-go in the headset

1. Look around and confirm tracking. Press **right B at Welcome** to skip for a quick smoke test. Face the dummy, press **left X**, stand still, and verify 100╬ô├Ñ├å75. Right A dashes. Right B resets. Hold right B for just over one second to exit a stuck lesson. Record ten seconds and replay the headset view plus mic before a full take.
2. If the latest branch imports or runs poorly, keep its working tree and use a separate clean copy at `505d372` for the earlier training/survival build or `f606d6f` for the simplest headset fixture. Report the first red Console error or a short video of the exact input and response. Never change main to make a lab build work.
3. Once the basics work, follow PracticeRoomDesign.md. Film clean takes per system before assembling 2╬ô├ç├┤4 minutes. Suggested cut: ~40s guide, ~40s movement and console, ~50s survival, ~55s targets, ~35s trophies and persistence. If a feature doesn't work, leave its point off and use backed-up evidence honestly. Show or name stats and distinguish body damage from networking.
4. In Unity's Play Mode Test Runner without an active XR display, `PracticeArenaSmokeTests` checks the authored station prefabs and the desktop guided hit, heal, side dodge and completion. The smoke tests compile; they have not yet run in the full Editor. The five trial-model and 12 record-model assertions ran outside Play Mode. The prior Link build reached the tutorial on Quest; this revision's headset behavior and the standalone APK still need verification.

Do not approve a merge, publish the unlisted video or submit Canvas until the exact package is reviewed. For the final write-up, use actual video times, disclose assistance as required by the course, and name anyone sharing a story. See the separate point ledger for planned claims, not awarded points.

## Poke and save check

After the basic smoke test, poke Shot with the left controller tip, withdraw fully, then poke it again after the first shot resolves. Also check Reset, Load and Comfort. Comfort toggles the dash vignette; the button shows ON/OFF and left-stick click still works. The same button should respond to a second tap without changing targets. A fresh install should say no record on Load. For a quick persistence test, poke **Start** on the right-side Survival console, hold left grip through one real Ward block, then leave with right B. Poke Save and wait for the confirmation on the console. Stop Play and start it again (or quit and relaunch the standalone app). Skip the lesson, return to the console and poke Load. Check that the previously empty shelf shows the trophy and the saved best score returns. If poke fails, click the right stick outside a trial to open **Practice records**: X saves and B loads, right stick closes. This route can demonstrate persistence but not physical poke. Film the Core outline and integrity before your third strike; B does not replace a shattered Core. Reopen the scene for a retake.

### Guided recording pass

Left X starts. Dash with right A, use left X to call a shot, then hold still for 100 to 75 HP. Squeeze right grip to heal without moving. In the dodge step, fire with X and wait for **Dodge now**. Hold the left stick sideways and press right A while the round is in flight. A forward dash does not score. The completion card stays up until X enters free practice. B resets a failed dodge; the kit and reset are separate. In free practice, push the right stick up, aim at the floor with the right controller and release over the green ring.

### Practice room layout and controls

After **Training complete**, press **left X** to return to the entrance. The center lane is for shots and Survival. Walk left with the left stick to reveal the target bench and baton; walk right for the poke console and record shelf. Pick **Standard** or **Hard** at the right-side console, then poke **Start**. If poke is unavailable, hold **left Y for one second** within 1.5 meters of the console for Standard. Press **right B** after a trial to return to practice. The two side areas stay out of the tutorial. On first open, let Unity import and compile XRI Starter Assets. The practice room mounts the same animated controllers, near/far rays and teleport modules as MP2 under the existing tracking origin. If the stock rig is not yet available, stop Play, use **Elemental > Lab > Install stock XR practice rig**, wait for Unity to compile, then restart Play. In the target bay, hold grip to grab the baton when the stock rig is active.

Use **right A** to dash in the current left-stick direction. In free practice, push the **right stick up**, aim at clear floor with the right controller, then release when the landing ring is green. Pull the stick down to cancel. The left-stick click still toggles comfort. While comfort is on, **hold left trigger and move right stick up/down** to adjust height instead of teleporting. **Left X** saves and **right B** loads in the records menu. A floating green HP gain and sound should play when a kit actually heals.

### Survival take

Start with **Standard**. The rival sidesteps and pauses to charge a bright fire ring. Let one fireball hit, hit right grip to repair, then hold left grip through another to show the open ice Ward and **BLOCKED** with no health lost. For a scored dodge, wait for the fireball to leave the rival, hold the left stick sideways, and press right A. **Hard** keeps the same goal and resources but throws faster fireballs with shorter tells and gaps. In the final five seconds, the timer turns amber and five rising ticks mark 5, 4, 3, 2, and 1. The cue stops when the run ends or is reset. The basic tutorial still uses the original dummy shot.
