using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Spawns the combo system into the multiplayer match scene ("ElementalArena") at runtime, so no scene has to reference it.
/// It never touches the Arena's own objects: it only adds one root, "Suhaas_ComboGame", and the HUD under the local rig.
/// </summary>
public static class ComboGameBootstrap
{
    public const string SceneName = "ElementalArena";
    public const string RootName = "Suhaas_ComboGame";
    public const string HudResource = "Suhaas_ComboHUD";
    public const float RigWaitSeconds = 10f;
    /// <summary>Orb attacks are slow: tolerance 2.0 makes the combo window 6 s (Perfect 2 s, Good 4 s). Only the arena's own ComboTuning is changed.</summary>
    public const float ArenaToleranceScale = 2f;

    // HUD pose, copied from the ComboHUD instance in ComboTest (local to the rig root).
    private static readonly Vector3 HudLocalPosition = new Vector3(-0.85f, 1.5f, 1.8f);
    private static readonly Quaternion HudLocalRotation = new Quaternion(0f, -0.1305262f, 0f, 0.9914449f);
    private const float HudScale = 0.0009f;

    // AfterSceneLoad only runs for the first scene of the app; the arena is normally loaded later from the lobby,
    // so the hook below also watches every later scene load.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Begin(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) { Begin(scene); }

    private static void Begin(Scene scene)
    {
        if (!scene.IsValid() || scene.name != SceneName) return;
        var go = new GameObject("Suhaas_ComboBootstrap");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<Runner>();
    }

    // Short-lived: waits for the local rig, builds or adopts the combo system, then removes itself.
    private sealed class Runner : MonoBehaviour
    {
        private IEnumerator Start()
        {
            float end = Time.unscaledTime + RigWaitSeconds;
            while (LocalRigReferences.Instance == null && Time.unscaledTime < end) yield return null;

            if (LocalRigReferences.Instance == null)
            {
                Debug.LogWarning("[Suhaas] No LocalRigReferences within " + RigWaitSeconds + " s; the combo system was not started.");
                Destroy(gameObject);
                yield break;
            }

            ComboSequenceRunner sequences = Build(LocalRigReferences.Instance);

            // The sequence runner spawns its chart targets in its own Start(), which may run after this point: keep them hidden
            // until the chart has loaded (or for at most ~2 s).
            if (sequences != null)
            {
                for (int i = 0; i < 120; i++)
                {
                    HideSequenceObjects(sequences);
                    if (sequences == null || sequences.Chart != null) { yield return null; HideSequenceObjects(sequences); break; }
                    yield return null;
                }
            }
            Destroy(gameObject);
        }
    }

    // Returns the sequence runner of an adopted system (so its targets can be kept hidden), else null.
    private static ComboSequenceRunner Build(LocalRigReferences rig)
    {
        GameObject rigRoot = rig.gameObject;
        ComboTracker existing = Object.FindAnyObjectByType<ComboTracker>(FindObjectsInactive.Include);
        if (existing != null) return Adopt(existing, rigRoot);
        Create(rigRoot);
        return null;
    }

    // A combo system is already in the scene (the Suhaas_CombosUltimates prefab instance): use it, minus the sequence game.
    private static ComboSequenceRunner Adopt(ComboTracker tracker, GameObject rigRoot)
    {
        GameObject host = tracker.gameObject;
        if (!host.activeInHierarchy)
            Debug.LogWarning("[Suhaas] The existing combo system '" + host.name + "' is inactive; the HUD will not find it.");

        if (tracker.Owner != rigRoot) tracker.Owner = rigRoot;
        ApplyArenaTuning(host.GetComponent<ComboTuning>());

        ComboSequenceRunner sequences = host.GetComponent<ComboSequenceRunner>();
        if (sequences != null) sequences.Enabled = false;   // hits are ignored, targets hide
        ComboLureSpawner lures = Object.FindAnyObjectByType<ComboLureSpawner>(FindObjectsInactive.Include);
        if (lures != null) Debug.LogWarning("[Suhaas] A ComboLureSpawner ('" + lures.name + "') exists in the scene; it was left alone.");

        ComboResources resources = host.GetComponent<ComboResources>();
        if (host.GetComponent<ComboUltimateWatcher>() == null) host.AddComponent<ComboUltimateWatcher>();

        GameObject hud = FindOrSpawnHud(rigRoot.transform);

        ComboMatchSync sync = host.GetComponent<ComboMatchSync>();
        if (sync == null) sync = host.AddComponent<ComboMatchSync>();
        sync.Init(hud, resources);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (host.GetComponent<ComboArenaDebug>() == null) host.AddComponent<ComboArenaDebug>();
#endif
        Debug.Log("[Suhaas] Adopted the combo system '" + host.name + "' in " + SceneName + ": owner = " + rigRoot.name +
                  ", sequences off" + (hud != null ? ", HUD on the rig." : ", no HUD."));
        return sequences;
    }

    private static void ApplyArenaTuning(ComboTuning tuning)
    {
        if (tuning == null) return;
        tuning.SetToleranceScale(ArenaToleranceScale);
        Debug.Log("[Suhaas] Arena timing: tolerance x" + tuning.ToleranceScale + " -> combo window " + tuning.ScaledComboWindow +
                  " s, Perfect " + tuning.ScaledPerfectWindow + " s, Good " + tuning.ScaledGoodWindow + " s.");
    }

    // Hides what the sequence runner spawned. Only the runner's own objects ("ComboTarget_*" and the "Targets" root it creates);
    // any other target it was given (a scene object such as a fallback dummy) is left alone and reported once.
    private static bool reportedForeignTarget;
    private static void HideSequenceObjects(ComboSequenceRunner sequences)
    {
        if (sequences == null) return;
        foreach (ComboTarget t in sequences.Targets)
        {
            if (t == null) continue;
            GameObject go = t.gameObject;
            if (go.name.StartsWith("ComboTarget_"))
            {
                Transform root = go.transform.parent;
                if (root != null && root.name == "Targets" && IsOnlyComboTargets(root)) root.gameObject.SetActive(false);
                else go.SetActive(false);
            }
            else if (!reportedForeignTarget)
            {
                reportedForeignTarget = true;
                Debug.LogWarning("[Suhaas] The sequence runner uses a scene object as a target ('" + go.name + "'); it was left alone.");
            }
        }
    }

    private static bool IsOnlyComboTargets(Transform root)
    {
        for (int i = 0; i < root.childCount; i++)
            if (!root.GetChild(i).name.StartsWith("ComboTarget_")) return false;
        return true;
    }

    // No combo system in the scene: build one.
    private static void Create(GameObject rigRoot)
    {
        if (GameObject.Find(RootName) != null) return;

        // Components are added in dependency order: the tracker and meter read their neighbours in OnEnable.
        var root = new GameObject(RootName);
        SceneManager.MoveGameObjectToScene(root, rigRoot.scene);
        ApplyArenaTuning(root.AddComponent<ComboTuning>());
        root.AddComponent<ComboJudge>();
        ComboTracker tracker = root.AddComponent<ComboTracker>();
        tracker.Owner = rigRoot;
        root.AddComponent<UltimateMeter>();
        ComboResources resources = root.AddComponent<ComboResources>();
        root.AddComponent<ComboStateHolder>();
        root.AddComponent<ComboUltimateWatcher>();

        // The HUD finds the tracker in its OnEnable, so it is created after the system above.
        GameObject hud = FindOrSpawnHud(rigRoot.transform);

        ComboMatchSync sync = root.AddComponent<ComboMatchSync>();
        sync.Init(hud, resources);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        root.AddComponent<ComboArenaDebug>();
#endif
        Debug.Log("[Suhaas] Combo system created in " + SceneName + (hud != null ? " (HUD on the rig)." : " (no HUD prefab found)."));
    }

    private static GameObject FindOrSpawnHud(Transform rigRoot)
    {
        ComboHUD existing = Object.FindAnyObjectByType<ComboHUD>(FindObjectsInactive.Include);
        GameObject hud = existing != null ? existing.gameObject : SpawnHud(rigRoot);
        if (hud == null) return null;
        ComboHUD script = hud.GetComponent<ComboHUD>();
        if (script != null) script.SetCompactMode(true);   // arena only: ComboTest and the level scenes never set this
        if (hud.GetComponent<HudHeadFollower>() == null) hud.AddComponent<HudHeadFollower>();
        return hud;
    }

    // The arena HUD follows the head: every frame it eases (about 0.25 s) to a spot in the head's yaw frame, 1.7 m away, 32 degrees to
    // the left and 14 degrees below eye level, facing the head with no roll (the same follow as MatchHUD, which uses the head's yaw only).
    //
    // Angular boxes (azimuth, positive = right; elevation, positive = up; degrees from the head, at text size Normal):
    //   ComboHUD live panel, 700 x 488 px at 0.0009 m/px = 0.63 x 0.44 m at 1.7 m:  az -42.5 .. -21.5,  el -21.4 .. -6.6
    //   MatchHUD centre text (Banner, Info, Score; canvas scale 0.0016 at 2.2 m, 980 px wide, y 215 .. -240 px, centred 0.05 m
    //     below the eyes):                                                           az -19.6 ..  19.6,  el -11.2 .. +7.6
    //   MatchHUD bars (top-left at (-1.4, 0.8) m, 0.67 m bars, round line 1.08 m, debug line 1.61 m wide, 0.29 m tall):
    //                                                                                az -32.5 ..  +5.5,  el +11.9 .. +18.8
    //   Daryl's Health HUD (head-locked, 1 m ahead, 300 x 50 px at 0.0015 m/px = 0.45 x 0.075 m; the prefab puts it at the middle,
    //     the scene may move it to the bottom, so any elevation is assumed):         az -12.7 .. +12.7,  el -45 .. +2.1
    // No box intersects the HUD: the closest is the MatchHUD centre text, 1.9 degrees away horizontally (1.2 at the largest zoom, 1.07).
    // The same check runs once at runtime with the real panel size and logs a warning if it fails.
    // The HUD's top edge stays below +14.5 and its bottom edge above -24 degrees (the comfort cone used by ComboCard).
    private sealed class HudHeadFollower : MonoBehaviour
    {
        private const float Distance = 1.7f, AzimuthDeg = 32f, PitchDownDeg = 14f, FollowRate = 12f;   // 12 per second: 95 % of the way in 0.25 s
        private const float TopDeg = 14.5f, BottomDeg = -24f;

        // az min, az max, el min, el max
        private static readonly float[][] OtherBoxes =
        {
            new[] { -19.6f, 19.6f, -11.2f, 7.6f },    // MatchHUD centre text
            new[] { -32.5f, 5.5f, 11.9f, 18.8f },     // MatchHUD bars and lines
            new[] { -12.7f, 12.7f, -45f, 2.1f },      // Daryl's Health HUD
        };

        private ComboHUD hudScript;
        private bool placed, checkedBoxes;
        private Vector3 yawForward = Vector3.forward;

        private void OnEnable() { hudScript = GetComponent<ComboHUD>(); placed = false; }

        private void LateUpdate()
        {
            LocalRigReferences rig = LocalRigReferences.Instance;
            if (rig == null || rig.head == null) return;
            Transform head = rig.head;

            Vector3 f = head.forward; f.y = 0f;
            if (f.sqrMagnitude > 0.01f) yawForward = f.normalized;   // looking straight up or down keeps the last yaw

            float halfAngle = hudScript != null ? Mathf.Atan(hudScript.PanelHeightMetres * 0.5f / Distance) * Mathf.Rad2Deg : 7f;
            float pitch = Mathf.Clamp(PitchDownDeg, halfAngle - TopDeg, -BottomDeg - halfAngle);   // keep both edges inside the cone

            Vector3 dir = Quaternion.LookRotation(yawForward) * (Quaternion.Euler(pitch, -AzimuthDeg, 0f) * Vector3.forward);
            Vector3 target = head.position + dir * Distance;
            Quaternion targetRot = Quaternion.LookRotation(dir, Vector3.up);   // faces the head, no roll

            if (!placed) { transform.SetPositionAndRotation(target, targetRot); placed = true; }
            else
            {
                float k = 1f - Mathf.Exp(-FollowRate * Time.unscaledDeltaTime);
                transform.SetPositionAndRotation(Vector3.Lerp(transform.position, target, k), Quaternion.Slerp(transform.rotation, targetRot, k));
            }

            if (!checkedBoxes && hudScript != null) { checkedBoxes = true; CheckBoxes(pitch); }
        }

        private void CheckBoxes(float pitch)
        {
            float halfW = Mathf.Atan(((RectTransform)transform).sizeDelta.x * transform.localScale.x * 0.5f / Distance) * Mathf.Rad2Deg;
            float halfH = Mathf.Atan(hudScript.PanelHeightMetres * 0.5f / Distance) * Mathf.Rad2Deg;
            float azMin = -AzimuthDeg - halfW, azMax = -AzimuthDeg + halfW, elMin = -pitch - halfH, elMax = -pitch + halfH;
            foreach (float[] b in OtherBoxes)
                if (azMin < b[1] && azMax > b[0] && elMin < b[3] && elMax > b[2])
                    Debug.LogWarning("[Suhaas] The combo HUD box (az " + azMin.ToString("F1") + ".." + azMax.ToString("F1") + ", el " +
                                     elMin.ToString("F1") + ".." + elMax.ToString("F1") + ") intersects another HUD box (az " + b[0] + ".." + b[1] + ", el " + b[2] + ".." + b[3] + ").");
            Debug.Log("[Suhaas] combo HUD box: az " + azMin.ToString("F1") + ".." + azMax.ToString("F1") + ", el " + elMin.ToString("F1") + ".." + elMax.ToString("F1"));
        }
    }

    private static GameObject SpawnHud(Transform rigRoot)
    {
        GameObject prefab = Resources.Load<GameObject>(HudResource);
        if (prefab == null)
        {
            Debug.LogWarning("[Suhaas] Resources/" + HudResource + " not found; running without the combo HUD.");
            return null;
        }
        GameObject hud = Object.Instantiate(prefab, rigRoot, false);
        hud.name = "ComboHUD";
        var rt = hud.transform as RectTransform;
        if (rt != null)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.localScale = Vector3.one * HudScale;
            rt.localRotation = HudLocalRotation;
            rt.anchoredPosition3D = HudLocalPosition;
        }
        else
        {
            hud.transform.localScale = Vector3.one * HudScale;
            hud.transform.SetLocalPositionAndRotation(HudLocalPosition, HudLocalRotation);
        }
        return hud;
    }
}
