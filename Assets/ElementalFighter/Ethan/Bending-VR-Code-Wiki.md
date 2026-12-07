# Elemental Bending VR: Code Wiki

A short reference for every script in the multiplayer part of the project (Unity + Photon PUN 2 + XR Interaction Toolkit).

## Architecture at a glance

| Area | Scripts |
|---|---|
| Scene flow and networking setup | `LobbyManager`, `RoomListItem`, `GameSceneManager`, `PersitantObj` |
| Local XR rig and movement | `LocalRigReferences`, `RigHeightFix`, `SimpleLocomotion`, `SimpleGravity` |
| Avatar data and appearance | `AvatarData` (+ `PropKeys`, `AvatarProfile`), `AvatarVariant`, `AvatarAppearance`, `AvatarCustomizationMenu`, `PreviewStandIn`, `SimpleMirror` |
| Avatar motion and sync | `NetworkedAvatar`, `HumanoidAvatarIK` |
| Roles, abilities, stats | `RoleManager`, `RoleAbilities`, `PlayerStats`, `PlayerHUD`, `NetworkedProjectile`, `SharedResources` |
| Networked props | `NetworkedGrabbable`, `NetworkedObjectSpawner` |
| Communication | `ProximityChat`, `VoiceSetup` |

**Data flow in one paragraph:** the player picks a look in the lobby (`AvatarCustomizationMenu` → `AvatarProfile`), which is saved to PlayerPrefs and pushed to Photon player properties. `LobbyManager` creates or joins a room and the host loads the game scene. `GameSceneManager` spawns the `NetworkedPlayer` prefab. `RoleManager` assigns a role and team, `NetworkedAvatar` streams head and hand poses, `AvatarAppearance` builds the avatar from player properties, and `HumanoidAvatarIK` animates the body from those three points.

---

## Scene flow and setup

### `LobbyManager.cs`
Lobby scene controller. Connects to Photon, lists open rooms, and lets the player host or join.
- `HostLobby()`, `JoinRandom()`, `JoinSelected(roomName)` are meant to be hooked to world-space UI buttons.
- Uses a fresh random `UserId` each run to avoid "already joined" clashes.
- Room list is rebuilt from `OnRoomListUpdate`; the host name is exposed through custom room properties.
- Master client loads the game scene; `AutomaticallySyncScene` brings everyone else along.

### `RoomListItem.cs`
One row in the lobby's room list (prefab = Button + TMP_Text).
- `Setup(RoomInfo, onJoin)` shows "<host>'s lobby  players/max", reading the `host` custom room property.
- The button is disabled when the room is full and calls back with the room name when clicked.
- Instantiated by `LobbyManager.Rebuild()`.

### `GameSceneManager.cs`
Game scene controller. Spawns the local player once the room is joined.
- Calls `AvatarProfile.Load()` and `Push()` so others see your look immediately.
- Picks a spawn point by actor number, moves the XR rig there, then calls `PhotonNetwork.Instantiate` for the player prefab.
- Host triggers `NetworkedObjectSpawner.SpawnIfNeeded()`.
- Falls back to Photon offline mode if the scene is played directly in the Editor.
- `LeaveToLobby()` leaves the room and reloads the lobby scene.

### `PersitantObj.cs`
Tiny helper that calls `DontDestroyOnLoad` on its GameObject.
- **Note:** the class inside is named `NewMonoBehaviourScript`, not `PersitantObj`. Unity requires the class name to match the file name, so it won't attach as-is. Rename one or the other. The empty `Start`/`Update` can be deleted.

---

## Local XR rig

### `LocalRigReferences.cs`
Singleton placed on the XR Origin. Exposes `head`, `leftHand`, and `rightHand` transforms so every other script can find the local player's tracked points through `LocalRigReferences.Instance`.

### `RigHeightFix.cs`
Fixes the "I'm huge / everything is tiny" problem caused by extra camera height stacked on top of floor-based headset tracking.
- Automatically removes the extra offset shortly after tracking starts.
- Manual fallback: squeeze both thumbsticks (or press **H** in the Editor) to set eye height to `assumedEyeHeight`.
- Logs a `[Bending] Rig state` line for debugging.

### `SimpleLocomotion.cs`
Self-contained VR locomotion on the XR Origin, with no XR Interaction Toolkit locomotion setup needed.
- **Left thumbstick:** smooth movement relative to where you look.
- **Right thumbstick:** flick left/right for snap turn; push forward and hold to aim a teleport arc, release to teleport.
- **Keyboard (testing):** WASD to move, Q/E to turn, hold **T** and release to teleport.
- Teleport arc is a physics-stepped projectile path that is only valid on mostly flat surfaces no higher than `maxLandingStep` above the origin (so you can't land on tables); the arc and reticle are colored valid/invalid.
- Disable any existing XR locomotion providers to avoid moving twice.

### `SimpleGravity.cs`
Safety net for "stuck floating in the air" on rigs with a `CharacterController`.
- Does nothing while the toolkit's gravity provider works.
- If height stays unchanged while `isGrounded` is false for `stuckSeconds`, it takes over, applies gravity until you land, then hands control back.

---

## Avatar data and appearance

### `AvatarData.cs`
Contains three things:
- **`PropKeys`**: string keys used in Photon player custom properties (avatar, hat, glasses, hair, clothes, sliders, role, team).
- **`AvatarData`**: serializable customization data (avatar index, hat, glasses, hair, clothes, and 13 normalized sliders), with `ToHashtable()` and `FromProps()` conversion.
- **`AvatarProfile`**: static holder of the local player's current look. It saves and loads via PlayerPrefs, raises a `Changed` event for the lobby preview, and `Push()` writes to Photon properties so remote clients update live.

### `AvatarVariant.cs`
Goes on the root of each humanoid avatar prefab.
- Holds references to renderers, swappable hats/glasses/hair/clothes, and anchors.
- `Apply(AvatarData)` toggles the chosen options, applies scale sliders (height, body width, head, hands, hat, glasses, eyes), and tints skin, hair, and clothes with a `MaterialPropertyBlock` (works with URP `_BaseColor` and Built-in `_Color`).
- `SetHeadLayer()` and `HideHeadFromOwner()` keep your own head from blocking your view.

### `AvatarAppearance.cs`
Builds the visible avatar from data.
- **Networked mode:** reads the owner's player properties and rebuilds when `OnPlayerPropertiesUpdate` fires.
- **Local preview mode (lobby):** reads `AvatarProfile.Current`, drives the avatar with your real head and hands, and puts head parts on a mirror-only layer (31).
- Instantiates the selected `AvatarVariant`, attaches `HumanoidAvatarIK`, and shows a `PreviewStandIn` if no avatar prefabs are registered.

### `AvatarCustomizationMenu.cs`
World-space VR menu for editing the look.
- 13 sliders plus next/previous buttons for avatar, hat, glasses, hair, and clothes (hats and glasses include a "none" option).
- Edits update the lobby mirror instantly and are pushed to Photon on a throttle (`pushInterval`).
- Matches `avatarCount` to the number of registered avatar variants automatically.

### `PreviewStandIn.cs`
Fallback mirror body made of primitives (sphere head, cube hands, capsule torso) that follows your real head and hands and is tinted by the skin and clothes sliders. Only visible to the mirror camera.

### `SimpleMirror.cs`
Lobby "magic mirror" built from a camera rendering into a `RenderTexture` shown on a quad.
- The quad's X scale is negative to flip the image; the camera sits just behind the quad and looks out toward the viewer.
- Configurable texture size, field of view, and camera offset; removes the camera's `AudioListener` and releases the texture on destroy.
- Works together with the mirror-only layer (31) used by `AvatarAppearance` so your head is visible in the mirror but not in your own view.

---

## Avatar motion and sync

### `NetworkedAvatar.cs`
Root of the `NetworkedPlayer` prefab.
- Owner copies the XR rig's head and hand poses into the avatar's target transforms.
- Streams those six values (position and rotation) via `IPunObservable`; remote clients smooth toward them with an exponential lerp/slerp.
- Runs early (`DefaultExecutionOrder(-100)`) so targets are ready before IK.
- Logs an error if no `LocalRigReferences` is found.

### `HumanoidAvatarIK.cs`
Full-body animation from only head and two hand targets, using Unity's built-in humanoid IK.
- Body yaw follows head yaw (smoothed); the body is positioned under the head with feet on the floor (it sinks a little when crouching).
- Hand IK with an elbow hint (`elbowOutward`) and per-hand position/rotation offsets.
- Optional `Speed` animator float, derived from head velocity, drives walk/idle blends.
- `autoFitHeight` scales the avatar about a second after spawn so its head matches the player's. `RecalibrateHeight()` redoes this.
- Requires a Humanoid rig with **IK Pass** enabled on the Animator's base layer.

---

## Roles, abilities, and stats

### `RoleManager.cs`
Assigns a role and team to the local player from their actor number (Fire, Water, Earth, Air, repeating).
- `teams` setting controls team count (set to 1 to test healing with two players).
- Stored in player custom properties; `GetRole()` and `GetTeam()` are static lookups used everywhere else.
- Defines the `PlayerRole` enum.

### `RoleAbilities.cs`
One ability per role, triggered by the trigger on either hand (or **F** / **G** in the Editor).

| Role | Ability | Effect |
|---|---|---|
| Firebender | Fireball | Spawns a networked projectile that damages the other team |
| Waterbender | Heal | Heals a teammate within `healRange` of your hand |
| Earthbender | EarthWall | Spends mana plus team essence, spawns a networked wall |
| Airbender | AirGust | Pushes nearby networked grabbables, taking ownership first |

- Each ability costs mana and reports feedback through the static `Message` event.
- `Describe()` provides the HUD text for each ability.

### `PlayerStats.cs`
Per-player health and mana.
- Owner is authoritative; values are synced to others through `IPunObservable`.
- Mana regenerates over time; `TrySpendMana()` gates abilities.
- `Damage()` and `Heal()` can be called by anyone and are routed to the owner by RPC.
- Fires a `Died` event and respawns after `respawnDelay`.
- Keeps a static `All` list for lookups (used by healing and the HUD).

### `NetworkedProjectile.cs`
Fireball prefab logic. The shooter owns it, moves it forward, and resolves hits locally.
- Damages players on the enemy team only; passes through teammates and the shooter.
- Destroyed on hitting the world or after `lifetime`.

### `PlayerHUD.cs`
Wrist display for the local player showing role and team, current ability description, health, mana, team essence, and the latest ability message (shown for a few seconds). Displays clear error text if `RoleAbilities` is missing from the prefab.

### `SharedResources.cs`
Team-shared "Essence" pool stored in room custom properties (synced to everyone, including late joiners).
- The **master client is the single authority**: spend and add requests are RPCs to it, which prevents two players overspending at once.
- `RequestSpend(team, amount, callback)` returns success or failure asynchronously; `RequestAdd(team, amount)` adds essence.
- Master initializes starting essence per team and applies passive regeneration each second; re-initializes after a master switch.
- Raises a `Changed(team, value)` event and updates an optional HUD text. Used by `RoleAbilities` (Earth wall) and `PlayerHUD`.

---

## Networked props

### `NetworkedGrabbable.cs`
Makes an `XRGrabInteractable` work across the network with ownership transfer.
- Grabbing (or hovering with a direct hand) requests ownership, so thrown objects keep their physics.
- Non-owners are frozen and follow the owner's transform stream; a second player grabbing takes over and cancels the first player's grab.
- `PushWithOwnership(impulse)` lets abilities push props they don't own yet.
- Objects that fall out of the world reset to their home position.

### `NetworkedObjectSpawner.cs`
Host-only spawner for shared props, created as **room objects** so they survive the host leaving.
- Configurable list of prefab names and counts laid out on a grid.
- A room property flag prevents double spawning if the host changes.

---

## Communication

### `ProximityChat.cs`
Text chat bubbles above a player's head, visible only to players within `hearingRange` and fading with distance.
- `Send(message)` is meant for quick-chat buttons or a virtual keyboard and uses an RPC to all players.
- Bubble billboards toward the local head and hides after `bubbleSeconds`.

---

### `VoiceSetup.cs`
Photon Voice setup on the `NetworkedPlayer` prefab, next to `PhotonVoiceView`.
- Makes remote voices fully 3D with linear rolloff (`minDistance` to `maxDistance`, silent beyond).
- Shows or hides a "talking" icon: for the local player when the recorder is transmitting, for others when `IsSpeaking`.
- `SetMuted(bool)` can be hooked to a mute button and toggles the local recorder's transmission.
- Prefab setup: the head child needs an `AudioSource` + `Speaker`; the root needs `PhotonVoiceView` with the primary recorder and that Speaker assigned.
- The `#if PUN_2_OR_NEWER` / `#warning` block at the top only prints a compiler warning and can be removed.

---

## Notes

- Prefabs loaded by name (`NetworkedPlayer`, `Fireball`, `EarthWall`, and the grabbable props) must be in a **Resources** folder.
- `NetworkedAvatar` should be in the PhotonView's Observed Components with **Unreliable** sync; `PlayerStats` also needs to be observed.
- `SharedResources` needs a `PhotonView` on the same scene object.
- `NetworkedGrabbable` uses fully qualified XRI 3.x type names, so it expects XR Interaction Toolkit 3.x.
