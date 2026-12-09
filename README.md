# Elemental VR Fighter

A multiplayer VR arena fighter for CS 417. Host or join a lobby, then face another player with elemental abilities and movement.

## Run from source

1. Install Git LFS, clone this repository, and run `git lfs pull`.
2. Open the repository in Unity Hub with **Unity 6000.5.6f1**. Install Android Build Support, SDK/NDK tools, and OpenJDK to build for Quest.
3. Start in [LobbyScene](Assets/Scenes/LobbyScene.unity). Host a room on one headset and join it on the other. The lobby loads [GameScene](Assets/Scenes/GameScene.unity).

For a standalone Quest build, select Android in **File → Build Profiles** and keep LobbyScene first and GameScene second. The separate test scenes are not the entry point for the team build.

## Contributors

- Daryl Okeke: movement and practice systems
- Giovanni Vera: elemental combat
- Suhaas Kowthalam Jois: combos and progression
- Ethan Olvera: multiplayer and match flow
