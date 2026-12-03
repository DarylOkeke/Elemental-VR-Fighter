# Practice lab handoff

Use the latest commit on `daryl/practice-reset-hud` (draft PR #4). Main and the other team's work are not the practice demo. On a Windows lab workstation, clone to its local drive rather than an EWS network folder:

```powershell
git clone --single-branch --branch daryl/practice-reset-hud https://github.com/DarylOkeke/Elemental-VR-Fighter.git Elemental-Practice-Lab
cd Elemental-Practice-Lab
git rev-parse --short HEAD
New-Item -ItemType File .elemental-lab
```

Open the cloned folder in Unity Hub with **6000.5.6f1**. In Editor, open `Assets/ElementalFighter/Daryl/PracticeArena.unity`. In the flat Game view, click Begin, Dash, Continue, Test shot, Continue, Reset, Continue. Stand still for the first hit. If there is an already configured running OpenXR headset display, the practice scene can instead keep tracking in the Editor. That path is not yet tested.

For a standalone Quest build: switch this clone to Android with Android Build Support, SDK, NDK and JDK available. Check Android OpenXR, Meta Quest Support and a Touch profile. With 4 GiB or more local disk free (more is better), choose **Elemental > Lab > Build private Quest practice APK**. The helper packages only PracticeArena, uses IL2CPP/ARM64 and a private debug package, restores the project settings it temporarily changes, and writes the APK to the neighboring LabBuild folder. If the menu is unavailable, use a separate Android Build Profile with **PracticeArena only**, IL2CPP and ARM64. The default scene list is not the practice scene. Install to an authorized test headset; do not publish or submit this private APK as a team release.

## Go/no-go in the headset

1. Look around and confirm tracking. Press **right B at Welcome** to skip for a quick smoke test. Face the dummy, press **right A**, stand still, and verify 100→75. Left X dashes. Right B resets. Hold right B for just over one second to exit a stuck lesson. Record ten seconds and replay the headset view plus mic before a full take.
2. If the latest branch imports or runs poorly, keep its working tree and use a separate clean copy at `505d372` for the earlier training/survival build or `f606d6f` for the simplest headset fixture. Report the first red Console error or a short video of the exact input and response. Never change main to make a lab build work.
3. Once the basics work, follow PracticeRoomDesign.md. Film clean takes per system before assembling 2–4 minutes. Suggested cut: ~40s guide, ~40s movement and console, ~50s survival, ~55s targets, ~35s trophies and persistence. If a feature doesn't work, leave its point off and use backed-up evidence honestly. Show or name stats and distinguish body damage from networking.
4. In Unity's Play Mode Test Runner without an active XR display, `PracticeArenaSmokeTests` checks the authored station prefabs and the desktop guided hit/reset lifecycle. The smoke tests compile; they have not yet run in the full Editor. The five trial-model and 12 record-model assertions ran outside Play Mode. No APK or headset success recorded yet.

Do not approve a merge, publish the unlisted video or submit Canvas until the exact package is reviewed. For the final write-up, use actual video times, disclose assistance as required by the course, and name anyone sharing a story. See the separate point ledger for planned claims, not awarded points.

## Poke and save check

After the basic smoke test, poke Shot with the left controller tip, withdraw fully, then poke it again after the first shot resolves. Also check Reset and Load. The same button should respond to a second tap without changing targets. A fresh install should say no record on Load. For a quick persistence test, start a trial with left Y, hold left grip through one real Ward block, then leave with right B. Save, quit and relaunch the whole app, skip the lesson and load the trophy record. If poke fails, click the right stick outside a trial to open **Practice records**: A saves and B loads, right stick closes. This route can demonstrate persistence but not physical poke. Film the Core outline and integrity before your third strike; B does not replace a shattered Core. Reopen the scene for a retake.
