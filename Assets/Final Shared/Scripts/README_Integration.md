# Best-of-3 fighter: integration guide

## Flow
1. **Lobby**: player picks an element (`LobbyElementPicker`, stored in Photon player props). Master loads `Arena` once the room has 2 players who both picked (`LobbyMatchStarter`). Rooms need MaxPlayers = 2.
2. **Arena**: `ArenaSpawner` assigns seats, moves the local rig, spawns the avatar. `MatchManager` (master drives, state in room props) goes WaitingForPlayers -> WaitingReady -> Countdown -> Fighting -> RoundEnd -> ... -> Summary.
3. **Summary** panel in the same scene, then "Back to lobby" (`MatchManager.ReturnToLobby`).

## Damage model
Attacker-authoritative hit detection, owner-authoritative health:
- Spells run unchanged and local on the caster's client.
- The opponent's avatar has a hit capsule (`RemotePlayerHitbox`, IDamageable). Teammates' code already calls `TakeDamage` on whatever IDamageable it touches, so orbs, thunder, tornado and rock beams just work. Damage is batched and RPC'd to the victim's `PlayerHealth`.
- Shields/walls/orbs/ultimate zones are mirrored to the opponent by `NetSpellReplica` (stand-in visuals). The shield stand-in has a collider and forwards damage to the real shield on its owner's client.
- A player reaching 0 HP reports it to the master (`MatchManager.ReportLocalDeath`).

## Prefabs / scene setup
- **Resources/SpellReplica**: empty GameObject + PhotonView (Observed Components: `NetSpellReplica`, Synchronization: Unreliable On Change, Ownership: Fixed) + `NetSpellReplica`.
- **Avatar prefab** (your existing one, in Resources): add `PlayerHealth` + `RemotePlayerHitbox` (assign `head`), add `PlayerHealth` to the PhotonView's Observed Components. Avatar root must sit at floor level. **Remove every other collider from the avatar** - the spell scripts destroy themselves on any solid collider, including your own avatar's.
- **Arena scene**: `ArenaSpawner` (prefab name, 2 spawn points facing each other, local rig), `MatchManager` (+ PhotonView, refs to spawner/loadout), `LocalBendingLoadout` on the local rig, `MatchHUD`, `SummaryPanel`, PokeButtons: Ready -> `MatchManager.ToggleLocalReady` (set `onlyForSeat` per spawn), Back -> `MatchManager.ReturnToLobby`. Tag your hand colliders `PlayerHand`.
- **Lobby scene**: `LobbyElementPicker` (buttons -> PickFire/Water/Earth/Air), `LobbyMatchStarter`.
- Both scenes in Build Settings. The benders must live on the local rig, not on the networked avatar prefab (otherwise remote copies would read your controllers).

## Patches to the teammates' scripts (all small, all additive)

### 1. Shield marker (stops orb/beam magnets from homing onto shields, including the opponent's stand-in)
Add `, IShield` to: `FireWallShield`, `AirShieldWall`, `EarthWallShield`, `WaterShieldWall`.
Then replace the shield exclusion chains with a single check:
- `FireOrbMove.cs` ~276, `AirOrbMove.cs` ~226, `EarthOrbMove.cs` ~460:
  `if (valid && c.GetComponentInParent<IShield>() != null) { valid = false; }`
- `FireUltimateController.cs` ~724, `AirUltimateController.cs` ~823, `EarthUltimateController.cs` ~1017:
  `if (nearby[i].GetComponentInParent<IShield>() != null) continue;`
  (Air keeps its extra `AirUltimateInvincibilityBarrier` check.)

### 2. Orbs (where each bender instantiates its orb)
- `FireHandBender`, after `activeOrb = orbObj.GetComponent<FireOrbMove>();`
  `SpellNet.TrackProjectile(orbObj.transform, ElementType.Fire);`
- `AirHandBender`: same with `ElementType.Air`.
- `EarthHandBender`: same with `ElementType.Earth`.
The replica follows the orb (held, growing, thrown) until it is destroyed.

### 3. Shields (right after the `Initialize(...)` call that creates them)
```csharp
// EarthHandBender.TransformOrbIntoEarthWall
var w = activeWall; SpellNet.TrackShield(w.transform, ElementType.Earth, w, () => w != null && w.IsHardened);
// FireHandBender.TransformOrbIntoFireWall
var w = activeWall; SpellNet.TrackShield(w.transform, ElementType.Fire, w, () => w != null && w.IsLockedWall);
// AirHandBender.TransformOrbIntoShield
var s = activeShield; SpellNet.TrackShield(s.transform, ElementType.Air, s, () => s != null && s.IsCloudHardened);
```

### 4. Ultimate zones (so the opponent can see and dodge them)
```csharp
// AirUltimateController, after activeTornado.Initialize(...)
var tw = activeTornado;
SpellNet.TrackZone(() => tw.transform.position, () => tw != null, ElementType.Air, tornadoBaseRadius + 0.55f);

// FireUltimateThunderBeam: add   public Vector3 GroundTarget => currentGroundTarget;
// FireUltimateController.BeginFireToThunderAttack, after beam.Initialize(...)
SpellNet.TrackZone(() => beam.GroundTarget, () => beam != null, ElementType.Fire, thunderGroundConeRadius + 0.45f);

// EarthUltimateRockBeam: add   public Vector3 TargetPoint => currentTargetPoint;
// EarthUltimateController, after beam.Initialize(...)
SpellNet.TrackZone(() => beam.TargetPoint, () => beam != null, ElementType.Earth, beamImpactRadius + 0.45f);
```

### 5. Air ultimate invincibility (otherwise the opponent's hits would still land on you)
In `AirUltimateInvincibilityBarrier` (bottom of AirUltimateController.cs):
```csharp
private void OnEnable()  { if (PlayerHealth.Local != null) PlayerHealth.Local.Invulnerable = true; }
private void OnDisable() { if (PlayerHealth.Local != null) PlayerHealth.Local.Invulnerable = false; }
```

### 6. Water
The Water scripts weren't in the upload. Same pattern: orb hook (2), shield hook (3, with `WaterShieldWall`), `IShield` (1), and any ultimate zone (4). Assign the Water ultimate controller to `LocalBendingLoadout.waterUltimates`. If the Water orb class has a different name, add it to `LocalBendingLoadout.HardReset`.

## Known limits / tuning
- Opponent sees simplified stand-ins (orb, slab, column), not the real shaders/particles. Upgrade path: swap the primitive in `BuildRemoteVisual` for per-element prefabs.
- Whole-arena ultimate effects (Fire/Air lighting, storm clouds) are local to the caster.
- HP is 100 (`PlayerHealth.maxHealth`). Thunder at 52 dps kills in about 2 s of contact, orb is 18 per hit; tune with your teammates.
- A double KO within 0.25 s counts as a draw and replays the round.
- If one player leaves mid-match, the other wins by forfeit and the summary shows it.
- `GestureRecognizer`, `GestureZoneCollider`, `ElementSelectionMenu` aren't referenced by any bender; I left them out. `ElementMenuSelector` is disabled in the arena (element is locked from the lobby).
- I haven't seen `UltimateState`, `CombatEvents`, `IDamageable`, or your existing lobby/avatar scripts, so verify the names in the loadout (`UltimateState.SetBendingDisabled(false)`) and spawner match.
