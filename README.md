# Elemental VR Fighter

We're building a 1v1 VR arena fighter based on elemental combat for CS 417.

## Getting started

1. Check out `main`.
2. Open the repository folder in Unity Hub with **Unity 6000.5.6f1**.
3. Open `Assets/ElementalFighter/Shared/Scenes/ElementalArena.unity` for the shared arena.

## Solo practice room

To try the practice demo, check out `daryl/practice-reset-hud` and open [PracticeArena](Assets/ElementalFighter/Daryl/PracticeArena.unity). The room teaches dash, damage and reset before opening free practice and a timed survival trial. The dummy gives us a repeatable way to test the player systems without a second player; this scene doesn't run a PvP match.

Use the [practice lab guide](Assets/ElementalFighter/Daryl/PracticeLabGuide.md) for the Quest setup and controls. The [room design notes](Assets/ElementalFighter/Daryl/PracticeRoomDesign.md) explain the stages and tests.

The project uses URP, OpenXR 1.17.1, XR Interaction Toolkit 3.5.1, and Input System 1.20.0.

## Project structure

Under `Assets/ElementalFighter/`:

- `Daryl/`: Daryl Okeke, movement, dodging, and health
- `Giovanni/`: Giovanni Vera, elemental combat
- `Suhaas/`: Suhaas Kowthalam Jois, combos and ultimates
- `Ethan/`: Ethan Olvera, multiplayer and rounds
- `Shared/Scenes/`: shared arena
