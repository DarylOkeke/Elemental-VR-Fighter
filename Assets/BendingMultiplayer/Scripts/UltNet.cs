using System;
using System.Collections.Generic;
using System.Reflection;
using Photon.Pun;
using UnityEngine;
using UnityEngine.Rendering;

// =====================================================================================================================
//  UltNet - makes the four ultimates (Fire / Water / Earth / Air) visible to the other player.
//
//  The ultimates build everything in code (no prefabs), so they cannot be mirrored by the prefab library.
//  Instead:
//    SENDER (your client)   UltNetSender watches UltimateState + the objects your ultimate scripts create
//                           (beams, tornado, wind shield, storm root, U-wall) and streams a tiny state packet through
//                           one networked UltNetProxy per ultimate.
//    RECEIVER (the opponent) UltNetProxy rebuilds the ultimate locally from that packet. Beams and the tornado are the
//                           REAL FireUltimateThunderBeam / WaterUltimateIceBeam / EarthUltimateRockBeam /
//                           AirUltimateTornado classes (so they look exactly like yours); storms, the wind shield, the
//                           cloud and the earth wall are rebuilt with the same particle settings.
//  Remote copies never deal damage (damage is still resolved on the attacker's client through the hurtbox).
//  It does not touch your teammates' ultimate scripts and never touches global lighting / UltimateState.
// =====================================================================================================================

/// <summary>Marks objects that are only a visual copy of someone else's ultimate.</summary>
public class UltNetGhostTag : MonoBehaviour
{
    public readonly List<Material> mats = new List<Material>();
    void OnDestroy()
    {
        for (int i = 0; i < mats.Count; i++) if (mats[i] != null) Destroy(mats[i]);
    }
}

/// <summary>Everything the opponent needs to redraw one of your ultimates.</summary>
public class UltNetSnap
{
    public byte element;
    public bool beamA, beamB, tornado, cloud, shield, storm, wall;
    public byte wallSolid; // 0-100 % of wall segments that are still solid
    public Vector3 beamAAnchor, beamATarget, beamBAnchor, beamBTarget, tornadoPos, cloudPos, shieldPos, stormCenter;
    public float stormX = 26f, stormZ = 26f, wallHeight = 1f;

    public bool Any { get { return beamA || beamB || tornado || cloud || shield || storm || wall; } }

    public void Write(PhotonStream s)
    {
        int f = (beamA ? 1 : 0) | (beamB ? 2 : 0) | (tornado ? 4 : 0) | (cloud ? 8 : 0) | (shield ? 16 : 0) | (storm ? 32 : 0) | (wall ? 64 : 0);
        s.SendNext(element);
        s.SendNext((byte)f);
        if (beamA) { s.SendNext(beamAAnchor); s.SendNext(beamATarget); }
        if (beamB) { s.SendNext(beamBAnchor); s.SendNext(beamBTarget); }
        if (tornado) s.SendNext(tornadoPos);
        if (cloud) s.SendNext(cloudPos);
        if (shield) s.SendNext(shieldPos);
        if (storm) { s.SendNext(stormCenter); s.SendNext(stormX); s.SendNext(stormZ); }
        if (wall) { s.SendNext(wallHeight); s.SendNext(wallSolid); }
    }

    public void Read(PhotonStream s)
    {
        element = (byte)s.ReceiveNext();
        int f = (byte)s.ReceiveNext();
        beamA = (f & 1) != 0; beamB = (f & 2) != 0; tornado = (f & 4) != 0; cloud = (f & 8) != 0;
        shield = (f & 16) != 0; storm = (f & 32) != 0; wall = (f & 64) != 0;
        if (beamA) { beamAAnchor = (Vector3)s.ReceiveNext(); beamATarget = (Vector3)s.ReceiveNext(); }
        if (beamB) { beamBAnchor = (Vector3)s.ReceiveNext(); beamBTarget = (Vector3)s.ReceiveNext(); }
        if (tornado) tornadoPos = (Vector3)s.ReceiveNext();
        if (cloud) cloudPos = (Vector3)s.ReceiveNext();
        if (shield) shieldPos = (Vector3)s.ReceiveNext();
        if (storm) { stormCenter = (Vector3)s.ReceiveNext(); stormX = (float)s.ReceiveNext(); stormZ = (float)s.ReceiveNext(); }
        if (wall) { wallHeight = (float)s.ReceiveNext(); wallSolid = (byte)s.ReceiveNext(); }
    }
}

/// <summary>
/// Lets PhotonNetwork.Instantiate("UltNetProxy") work without a prefab asset: the proxy is built in code.
/// Every other prefab name is handed to whatever pool was installed before (the normal DefaultPool).
/// </summary>
public class UltNetPool : IPunPrefabPool
{
    readonly IPunPrefabPool inner;
    UltNetPool(IPunPrefabPool inner) { this.inner = inner ?? new DefaultPool(); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    public static void Install()
    {
        if (PhotonNetwork.PrefabPool is UltNetPool) return;
        PhotonNetwork.PrefabPool = new UltNetPool(PhotonNetwork.PrefabPool);
    }

    public GameObject Instantiate(string prefabId, Vector3 position, Quaternion rotation)
    {
        if (prefabId != UltNetProxy.PrefabName) return inner.Instantiate(prefabId, position, rotation);

        GameObject go = new GameObject(UltNetProxy.PrefabName);
        go.SetActive(false); // PUN activates it after assigning the view id
        go.transform.SetPositionAndRotation(position, rotation);
        PhotonView pv = go.AddComponent<PhotonView>();
        UltNetProxy proxy = go.AddComponent<UltNetProxy>();
        pv.Synchronization = ViewSynchronization.Unreliable;
        pv.ObservedComponents = new List<Component> { proxy };
        return go;
    }

    public void Destroy(GameObject gameObject)
    {
        if (gameObject != null && gameObject.GetComponent<UltNetProxy>() != null) UnityEngine.Object.Destroy(gameObject);
        else inner.Destroy(gameObject);
    }
}

/// <summary>
/// One networked object per ultimate you cast. The owner writes the snapshot, everybody else redraws it.
/// </summary>
public class UltNetProxy : MonoBehaviourPun, IPunObservable
{
    public const string PrefabName = "UltNetProxy";
    public static int RemoteCount { get; private set; }

    public readonly UltNetSnap snap = new UltNetSnap();

    public class Ghost
    {
        public GameObject go;
        public Action<Vector3> steer;
        public Action stop;
        public UltNetWall wall;
    }

    Ghost beamA, beamB, tornado, cloud, shield, storm, wallG;
    Vector3 head;
    bool remote;
    float lastRecv, wallMissing;

    void Start()
    {
        remote = !photonView.IsMine;
        object[] d = photonView.InstantiationData;
        if (d != null && d.Length >= 3) head = new Vector3((float)d[0], (float)d[1], (float)d[2]);
        if (remote) RemoteCount++;
    }

    void OnDestroy()
    {
        if (!remote) return;
        RemoteCount--;
        ReleaseAll();
    }

    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting) snap.Write(stream);
        else { snap.Read(stream); lastRecv = Time.time; }
    }

    public void SendWall(float[] data) { photonView.RPC("RPC_Wall", RpcTarget.Others, data); }

    [PunRPC]
    void RPC_Wall(float[] d)
    {
        if (photonView.IsMine || d == null || d.Length < 6) return;
        Retire(ref wallG);
        EarthUltimateController c = First<EarthUltimateController>();
        GameObject go = UltNetFx.Ghost("UltGhost_UWall");
        UltNetWall w = go.AddComponent<UltNetWall>();
        w.Build(d, c);
        wallG = new Ghost { go = go, wall = w, stop = w.Crumble };
        wallMissing = 0f;
    }

    // ------------------------------------------------------------------ remote: redraw

    void Update()
    {
        if (!remote) return;
        if (lastRecv > 0f && Time.time - lastRecv > 6f) { ReleaseAll(); return; } // sender vanished

        UltNetSnap s = snap;
        ElementType el = (ElementType)(int)s.element;

        // beams (Fire / Water / Earth)
        if (s.beamA)
        {
            if (beamA == null) beamA = MakeBeam(el, s.beamAAnchor, s.beamATarget);
            if (beamA != null && beamA.go != null && beamA.steer != null) beamA.steer(s.beamATarget);
        }
        else Retire(ref beamA);

        if (s.beamB)
        {
            if (beamB == null) beamB = MakeBeam(el, s.beamBAnchor, s.beamBTarget);
            if (beamB != null && beamB.go != null && beamB.steer != null) beamB.steer(s.beamBTarget);
        }
        else Retire(ref beamB);

        // air: tornado, waiting cloud, wind shield
        if (s.tornado)
        {
            if (tornado == null) tornado = MakeTornado(s.tornadoPos);
            if (tornado != null && tornado.go != null) tornado.steer(s.tornadoPos);
        }
        else Retire(ref tornado);

        if (s.cloud)
        {
            if (cloud == null) cloud = MakeCloud(s.cloudPos);
            if (cloud != null && cloud.go != null) cloud.steer(s.cloudPos);
        }
        else Retire(ref cloud);

        if (s.shield)
        {
            if (shield == null) shield = MakeShield(s.shieldPos);
            if (shield != null && shield.go != null) shield.steer(s.shieldPos);
        }
        else Retire(ref shield);

        // fire / water storm
        if (s.storm)
        {
            if (storm == null) storm = MakeStorm(el);
        }
        else Retire(ref storm);

        // earth wall (built by RPC, driven by the snapshot)
        if (wallG != null)
        {
            if (wallG.go == null) wallG = null;
            else if (s.wall) { wallMissing = 0f; wallG.wall.SetState(s.wallHeight, s.wallSolid); }
            else
            {
                wallMissing += Time.deltaTime;
                if (wallMissing > 0.6f) Retire(ref wallG);
            }
        }
    }

    void ReleaseAll()
    {
        Retire(ref beamA); Retire(ref beamB); Retire(ref tornado); Retire(ref cloud);
        Retire(ref shield); Retire(ref storm); Retire(ref wallG);
    }

    static void Retire(ref Ghost g)
    {
        if (g == null) return;
        if (g.go != null && g.stop != null) g.stop();
        g = null;
    }

    static T First<T>() where T : UnityEngine.Object
    {
        return UnityEngine.Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);
    }

    // ------------------------------------------------------------------ builders (use the real effect classes where possible)

    Ghost MakeBeam(ElementType el, Vector3 anchor, Vector3 target)
    {
        GameObject go = UltNetFx.Ghost("UltGhost_Beam_" + el);
        Ghost g = new Ghost { go = go };
        switch (el)
        {
            case ElementType.Fire:
                {
                    FireUltimateController c = First<FireUltimateController>();
                    FireUltimateThunderBeam b = go.AddComponent<FireUltimateThunderBeam>();
                    b.Initialize(go, anchor, target,
                        c != null ? c.thunderCloudConeRadius : 2.65f,
                        c != null ? c.thunderGroundConeRadius : 1.10f, 0f);
                    float sp = c != null ? c.beamSteerFollowSpeed : 14f;
                    g.steer = p => b.UpdateGroundTarget(p, sp);
                    g.stop = b.StopAndDissolve;
                    return g;
                }
            case ElementType.Water:
                {
                    WaterUltimateController c = First<WaterUltimateController>();
                    WaterUltimateIceBeam b = go.AddComponent<WaterUltimateIceBeam>();
                    b.Initialize(go, anchor, target,
                        c != null ? c.cloudConeRadius : 2.8f,
                        c != null ? c.groundConeRadius : 1.05f, 0f,
                        c != null ? c.iceShardMaterial : null);
                    float sp = c != null ? c.beamSteerFollowSpeed : 14f;
                    g.steer = p => b.UpdateGroundTarget(p, sp);
                    g.stop = b.StopAndDissolve;
                    return g;
                }
            case ElementType.Earth:
                {
                    EarthUltimateController c = First<EarthUltimateController>();
                    EarthUltimateRockBeam b = go.AddComponent<EarthUltimateRockBeam>();
                    b.Initialize(go, anchor, target,
                        c != null ? c.wallBeamStartRadius : 1.15f,
                        c != null ? c.beamImpactRadius : 0.95f, 0f,
                        c != null ? c.customRockBeamMaterial : null);
                    float sp = c != null ? c.beamSteerFollowSpeed : 14f;
                    g.steer = p => b.UpdateTargetPoint(p, sp);
                    g.stop = b.StopAndDissolve;
                    return g;
                }
        }
        Destroy(go);
        return null;
    }

    Ghost MakeTornado(Vector3 pos)
    {
        AirUltimateController c = First<AirUltimateController>();
        GameObject go = UltNetFx.Ghost("UltGhost_Tornado");
        AirUltimateTornado t = go.AddComponent<AirUltimateTornado>();
        t.Initialize(go, pos,
            c != null ? c.cloudHeight : 15f,
            c != null ? c.tornadoBaseRadius : 2.15f,
            c != null ? c.tornadoTopRadius : 5.2f, 0f,
            c != null ? c.cloudSpiralDissolveDuration : 0.65f);
        float speed = c != null ? Mathf.Max(c.tornadoMaxMoveSpeed, 8f) : 8f; // a bit quicker than yours: the stream is already smoothed
        return new Ghost { go = go, steer = p => t.UpdateTargetPosition(p, speed), stop = t.StopAndDissolve };
    }

    Ghost MakeCloud(Vector3 pos)
    {
        GameObject go = UltNetFx.BuildAirCloud(pos);
        return new Ghost
        {
            go = go,
            steer = p => { if (go != null) go.transform.position = Vector3.Lerp(go.transform.position, p, Time.deltaTime * 10f); },
            stop = () => UltNetFx.Dissolve(go, 1.6f)
        };
    }

    Ghost MakeShield(Vector3 pos)
    {
        AirUltimateController c = First<AirUltimateController>();
        GameObject go = UltNetFx.BuildWindShield(pos, c != null ? c.shieldSphereRadius : 1.85f);
        float spin = c != null ? c.shieldSpinSpeed : 38f;
        return new Ghost
        {
            go = go,
            steer = p =>
            {
                if (go == null) return;
                go.transform.position = Vector3.Lerp(go.transform.position, p, Time.deltaTime * 6f);
                go.transform.Rotate(Vector3.up, spin * Time.deltaTime, Space.World);
            },
            stop = () => UltNetFx.Dissolve(go, 1.5f)
        };
    }

    Ghost MakeStorm(ElementType el)
    {
        float h = 15f;
        if (el == ElementType.Fire) { FireUltimateController c = First<FireUltimateController>(); if (c != null) h = c.cloudHeight; }
        else { WaterUltimateController c = First<WaterUltimateController>(); if (c != null) h = c.cloudHeight; }
        GameObject go = UltNetFx.BuildStorm(el, snap.stormCenter, new Vector2(snap.stormX, snap.stormZ), head, h);
        UltNetStorm fx = go.GetComponent<UltNetStorm>();
        return new Ghost { go = go, stop = fx.Release };
    }
}

/// <summary>
/// Goes on the local XR rig (added by FighterRig). Detects YOUR ultimate and streams it through an UltNetProxy.
/// </summary>
public class UltNetSender : MonoBehaviour
{
    static UltNetSender instance;
    /// <summary>True while ultimates are being mirrored by UltNet (SpellNet then skips its placeholder zone shapes).</summary>
    public static bool Active { get { return instance != null; } }

    UltNetProxy proxy;
    ElementType element;
    float endAt, nextScan, blockUntil;

    MonoBehaviour slotA, slotB;
    AirUltimateTornado tornadoSrc;
    AirUltimateInvincibilityBarrier shieldSrc;
    GameObject stormObj, wallObj, cloudObj;
    bool wallSent, stormSized;
    readonly List<BoxCollider> wallCols = new List<BoxCollider>();

    static readonly Dictionary<string, FieldInfo> fields = new Dictionary<string, FieldInfo>();

    void Awake() { instance = this; UltNetPool.Install(); }
    void OnDestroy() { if (instance == this) instance = null; Kill(); }

    /// <summary>Round change / leaving: drop your streamed ultimate right now.</summary>
    public static void ClearAll()
    {
        if (instance == null) return;
        instance.Kill();
        instance.blockUntil = Time.time + 0.5f;
    }

    void Update()
    {
        if (!PhotonNetwork.InRoom) { if (proxy != null) Kill(); return; }

        bool active = UltimateState.IsAnyUltimateActive;
        if (active)
        {
            element = UltimateState.ActiveElement;
            endAt = 0f;
            if (proxy == null) Begin();
        }
        else if (proxy != null && endAt <= 0f) endAt = Time.time + 4f;

        if (proxy == null) return;
        Sample();
        if (!active && (!proxy.snap.Any || Time.time > endAt)) Kill();
    }

    void Begin()
    {
        if (Time.time < blockUntil) return;
        Vector3 head = transform.position;
        if (LocalRigReferences.Instance != null && LocalRigReferences.Instance.head != null) head = LocalRigReferences.Instance.head.position;
        else if (Camera.main != null) head = Camera.main.transform.position;

        GameObject go = PhotonNetwork.Instantiate(UltNetProxy.PrefabName, head, Quaternion.identity, 0, new object[] { head.x, head.y, head.z });
        proxy = go != null ? go.GetComponent<UltNetProxy>() : null;
        if (proxy == null) { blockUntil = Time.time + 5f; Debug.LogWarning("[UltNet] could not create the ultimate proxy."); return; }

        slotA = slotB = null; tornadoSrc = null; shieldSrc = null;
        stormObj = wallObj = cloudObj = null;
        wallSent = false; stormSized = false; wallCols.Clear(); nextScan = 0f;
    }

    void Kill()
    {
        if (proxy != null)
        {
            if (PhotonNetwork.InRoom && proxy.photonView.IsMine) PhotonNetwork.Destroy(proxy.gameObject);
            else Destroy(proxy.gameObject);
        }
        proxy = null; endAt = 0f;
        slotA = slotB = null; tornadoSrc = null; shieldSrc = null;
        stormObj = wallObj = cloudObj = null;
        wallSent = false; wallCols.Clear();
    }

    // ------------------------------------------------------------------ sampling

    void Sample()
    {
        UltNetSnap s = proxy.snap;
        s.element = (byte)(int)element;
        bool scan = Time.time >= nextScan;
        if (scan) nextScan = Time.time + 0.2f;

        // ---- beams: Fire / Water / Earth
        if (element == ElementType.Fire || element == ElementType.Water || element == ElementType.Earth)
        {
            if (scan) DiscoverBeams();
            Vector3 a, t;
            s.beamA = ReadBeam(slotA, out a, out t); s.beamAAnchor = a; s.beamATarget = t;
            s.beamB = ReadBeam(slotB, out a, out t); s.beamBAnchor = a; s.beamBTarget = t;
        }
        else { s.beamA = false; s.beamB = false; }

        // ---- storm: Fire / Water
        if (element == ElementType.Fire || element == ElementType.Water)
        {
            if (stormObj == null && scan)
            {
                stormObj = GameObject.Find(element == ElementType.Fire ? "FireUltimate_StormArena" : "WaterUltimate_StormArena");
                stormSized = false;
            }
            s.storm = stormObj != null;
            if (s.storm)
            {
                s.stormCenter = stormObj.transform.position;
                if (!stormSized && scan)
                {
                    ParticleSystem ps = stormObj.GetComponentInChildren<ParticleSystem>();
                    if (ps != null)
                    {
                        Vector3 box = ps.shape.scale;
                        s.stormX = Mathf.Clamp(box.x / 1.15f, 10f, 80f);
                        s.stormZ = Mathf.Clamp(box.z / 1.15f, 10f, 80f);
                        stormSized = true;
                    }
                }
            }
        }
        else s.storm = false;

        // ---- earth wall
        if (element == ElementType.Earth)
        {
            if (wallObj == null && scan) { wallObj = GameObject.Find("EarthUltimate_UWall"); wallSent = false; wallCols.Clear(); }
            if (wallObj != null)
            {
                if (!wallSent) SendWall();
                s.wall = wallSent;
                if (wallSent)
                {
                    float sum = 0f; int n = 0, solid = 0;
                    for (int i = 0; i < wallCols.Count; i++)
                    {
                        BoxCollider bc = wallCols[i];
                        if (bc == null) continue;
                        sum += bc.size.y; n++;
                        if (bc.enabled) solid++;
                    }
                    s.wallHeight = n > 0 ? sum / n : 1f;
                    s.wallSolid = (byte)(n > 0 ? solid * 100 / n : 0);
                }
            }
            else s.wall = false;
        }
        else s.wall = false;

        // ---- air: tornado, wind shield, waiting cloud
        if (element == ElementType.Air)
        {
            if (scan) DiscoverAir();

            bool tor = tornadoSrc != null && !IsStopping(tornadoSrc);
            s.tornado = tor;
            if (tor) s.tornadoPos = tornadoSrc.transform.position;

            bool sh = false;
            if (shieldSrc != null)
            {
                SphereCollider sc = shieldSrc.GetComponent<SphereCollider>();
                sh = sc != null && sc.enabled;
                if (!sh) shieldSrc = null;
            }
            s.shield = sh;
            if (sh) s.shieldPos = shieldSrc.transform.position;

            s.cloud = cloudObj != null;
            if (s.cloud) s.cloudPos = cloudObj.transform.position;
        }
        else { s.tornado = false; s.shield = false; s.cloud = false; }
    }

    void DiscoverBeams()
    {
        MonoBehaviour[] found;
        switch (element)
        {
            case ElementType.Fire: found = FindObjectsByType<FireUltimateThunderBeam>(FindObjectsSortMode.None); break;
            case ElementType.Water: found = FindObjectsByType<WaterUltimateIceBeam>(FindObjectsSortMode.None); break;
            default: found = FindObjectsByType<EarthUltimateRockBeam>(FindObjectsSortMode.None); break;
        }
        for (int i = 0; i < found.Length; i++)
        {
            MonoBehaviour b = found[i];
            if (b == null || b.GetComponent<UltNetGhostTag>() != null || IsStopping(b)) continue;
            if (b.name.EndsWith("RTouch", StringComparison.Ordinal)) { if (slotB == null || IsStopping(slotB)) slotB = b; }
            else { if (slotA == null || IsStopping(slotA)) slotA = b; }
        }
    }

    void DiscoverAir()
    {
        if (tornadoSrc == null || IsStopping(tornadoSrc))
        {
            tornadoSrc = null;
            AirUltimateTornado[] ts = FindObjectsByType<AirUltimateTornado>(FindObjectsSortMode.None);
            for (int i = 0; i < ts.Length; i++)
                if (ts[i] != null && ts[i].GetComponent<UltNetGhostTag>() == null && !IsStopping(ts[i])) { tornadoSrc = ts[i]; break; }
        }
        if (shieldSrc == null)
        {
            AirUltimateInvincibilityBarrier[] bs = FindObjectsByType<AirUltimateInvincibilityBarrier>(FindObjectsSortMode.None);
            for (int i = 0; i < bs.Length; i++)
            {
                SphereCollider sc = bs[i] != null ? bs[i].GetComponent<SphereCollider>() : null;
                if (sc != null && sc.enabled) { shieldSrc = bs[i]; break; }
            }
        }
        if (cloudObj == null) cloudObj = GameObject.Find("AirUltimate_WaitingCloud");
    }

    void SendWall()
    {
        wallCols.Clear();
        List<float> d = new List<float>();
        foreach (Transform c in wallObj.transform)
        {
            if (!c.name.StartsWith("UWall_", StringComparison.Ordinal)) continue;
            BoxCollider bc = c.GetComponent<BoxCollider>();
            if (bc == null) continue;
            wallCols.Add(bc);
            Vector3 p = c.position;
            d.Add(p.x); d.Add(p.y); d.Add(p.z); d.Add(c.eulerAngles.y); d.Add(bc.size.x); d.Add(bc.size.z);
        }
        if (wallCols.Count == 0) return; // not built yet, try again next frame
        wallSent = true;
        proxy.SendWall(d.ToArray());
    }

    // ------------------------------------------------------------------ reflection helpers (private fields of the ultimate scripts)

    static FieldInfo Field(Type t, string name)
    {
        string key = t.FullName + "." + name;
        FieldInfo f;
        if (!fields.TryGetValue(key, out f))
        {
            f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            fields[key] = f;
        }
        return f;
    }

    static bool IsStopping(MonoBehaviour b)
    {
        if (b == null) return true;
        FieldInfo f = Field(b.GetType(), "isStopping");
        return f != null && (bool)f.GetValue(b);
    }

    static Vector3 GetVec(MonoBehaviour b, string name, Vector3 fallback)
    {
        FieldInfo f = Field(b.GetType(), name);
        return f != null ? (Vector3)f.GetValue(b) : fallback;
    }

    static bool ReadBeam(MonoBehaviour b, out Vector3 anchor, out Vector3 target)
    {
        anchor = target = Vector3.zero;
        if (b == null || IsStopping(b)) return false;

        FireUltimateThunderBeam f = b as FireUltimateThunderBeam;
        if (f != null) { target = GetVec(b, "currentGroundTarget", Vector3.zero); anchor = GetVec(b, "cloudAnchor", target + Vector3.up * 15f); return true; }

        WaterUltimateIceBeam w = b as WaterUltimateIceBeam;
        if (w != null) { target = GetVec(b, "currentGroundTarget", Vector3.zero); anchor = GetVec(b, "cloudAnchor", target + Vector3.up * 15f); return true; }

        EarthUltimateRockBeam e = b as EarthUltimateRockBeam;
        if (e != null) { anchor = GetVec(b, "wallAnchor", Vector3.zero); target = GetVec(b, "currentTargetPoint", Vector3.zero); return true; }
        return false;
    }
}

/// <summary>Drives the lava-ripple growth / fade of a rebuilt storm and tears it down gracefully.</summary>
public class UltNetStorm : MonoBehaviour
{
    public readonly List<Material> ripples = new List<Material>();
    float age, relAge;
    bool releasing;

    void Update()
    {
        age += Time.deltaTime;
        if (age < 1.2f)
        {
            float t = Mathf.Clamp01(age / 0.85f);
            float eased = 1f - Mathf.Pow(1f - t, 2.5f);
            for (int i = 0; i < ripples.Count; i++)
                if (ripples[i] != null && ripples[i].HasProperty("_Growth")) ripples[i].SetFloat("_Growth", eased);
        }
        if (releasing)
        {
            relAge += Time.deltaTime;
            float k = Mathf.Clamp01(relAge / 1.4f);
            for (int i = 0; i < ripples.Count; i++)
                if (ripples[i] != null && ripples[i].HasProperty("_FadeOut")) ripples[i].SetFloat("_FadeOut", k);
        }
    }

    public void Release()
    {
        if (releasing) return;
        releasing = true;
        UltNetFx.Dissolve(gameObject, 2.5f);
    }
}

/// <summary>Rebuilt copy of the opponent's Earth U-wall: rock chunks around a core, same height / crumble behaviour.</summary>
public class UltNetWall : MonoBehaviour
{
    class Chunk { public Transform t; public float tier; public Vector3 baseScale, off, axis, vel; public float spin; }
    class Seg
    {
        public Transform t, core;
        public BoxCollider col;
        public float w, d, variance, order, lastH = -1f;
        public bool shown;
        public readonly List<Chunk> chunks = new List<Chunk>();
    }

    readonly List<Seg> segs = new List<Seg>();
    Material mat;
    Vector3 centroid;
    float maxH = 13f, born, height = 1f, crumbleAge;
    const float RippleTime = 1.05f;
    bool crumbling, everSolid, solid;

    public void Build(float[] data, EarthUltimateController c)
    {
        born = Time.time;
        maxH = c != null ? c.maxWallHeight : 13f;
        mat = MakeMaterial(c);
        GetComponent<UltNetGhostTag>().mats.Add(mat);

        Mesh[] rocks = EarthUltimateRockBeam.GetFullerRockMeshes();
        Mesh box = UltNetFx.BaseBox();
        int n = data.Length / 6;
        int half = Mathf.Max(1, n / 2);
        const int tiers = 5;

        for (int i = 0; i < n; i++)
        {
            Vector3 p = new Vector3(data[i * 6], data[i * 6 + 1], data[i * 6 + 2]);
            float yaw = data[i * 6 + 3], w = data[i * 6 + 4], dep = data[i * 6 + 5];
            centroid += p / n;

            System.Random rng = new System.Random(i * 97 + 13);
            Seg s = new Seg { w = w, d = dep, variance = R(rng, 0.90f, 1.10f), order = half > 1 ? (float)(i % half) / (half - 1) : 0f };

            GameObject so = new GameObject("UWall_" + i);
            so.transform.SetParent(transform, false);
            so.transform.position = p;
            so.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            s.t = so.transform;

            s.col = so.AddComponent<BoxCollider>();
            s.col.size = new Vector3(w, 1f, dep);
            s.col.center = new Vector3(0f, 0.5f, 0f);
            s.col.enabled = false;

            GameObject core = new GameObject("InnerEarthCore");
            core.transform.SetParent(so.transform, false);
            core.AddComponent<MeshFilter>().sharedMesh = box;
            MeshRenderer cmr = core.AddComponent<MeshRenderer>();
            cmr.sharedMaterial = mat;
            cmr.shadowCastingMode = ShadowCastingMode.Off;
            s.core = core.transform;

            for (int r = 0; r < tiers; r++)
            {
                float tier = (r + 0.45f) / tiers;
                GameObject ch = new GameObject("RockChunk_" + r);
                ch.transform.SetParent(so.transform, false);
                ch.AddComponent<MeshFilter>().sharedMesh = rocks[(i * 3 + r + (i >= half ? 1 : 0)) % rocks.Length];
                MeshRenderer mr = ch.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;

                float taper = Mathf.Lerp(1.10f, 0.84f, tier);
                Chunk k = new Chunk
                {
                    t = ch.transform,
                    tier = tier,
                    baseScale = new Vector3(w * taper * R(rng, 1.05f, 1.32f), (maxH / tiers) * R(rng, 1.45f, 1.85f), dep * taper * R(rng, 1.22f, 1.48f)),
                    off = new Vector3(R(rng, -w * 0.14f, w * 0.14f), 0f, R(rng, -dep * 0.10f, dep * 0.10f)),
                    axis = UnityEngine.Random.onUnitSphere,
                    spin = UnityEngine.Random.Range(90f, 240f)
                };
                ch.transform.localRotation = Quaternion.Euler(R(rng, -14f, 14f), R(rng, 0f, 360f), R(rng, -14f, 14f));
                ch.transform.localScale = Vector3.zero;
                s.chunks.Add(k);
            }
            so.SetActive(false);
            segs.Add(s);
        }
    }

    static float R(System.Random rng, float lo, float hi) { return lo + (float)rng.NextDouble() * (hi - lo); }

    static Material MakeMaterial(EarthUltimateController c)
    {
        Material m;
        if (c != null && c.customEarthWallMaterial != null) m = new Material(c.customEarthWallMaterial);
        else
        {
            Shader rock = Shader.Find("Gio/EarthUltimateRock");
            if (rock != null) m = new Material(rock);
            else
            {
                Shader fb = Shader.Find("Universal Render Pipeline/Lit");
                if (fb == null) fb = Shader.Find("Universal Render Pipeline/Unlit");
                if (fb == null) fb = Shader.Find("Sprites/Default");
                m = new Material(fb);
                Color col = new Color(0.31f, 0.22f, 0.14f, 1f);
                m.SetColor("_BaseColor", col);
                m.color = col;
            }
        }
        if (m.HasProperty("_Hardness")) m.SetFloat("_Hardness", 1f);
        if (m.HasProperty("_HardenFlash")) m.SetFloat("_HardenFlash", 0f);
        return m;
    }

    /// <summary>Height / solidity streamed from the owner (their colliders shrink as chunks break).</summary>
    public void SetState(float h, byte solidPct)
    {
        if (crumbling) return;
        height = h;
        solid = solidPct > 5;
        if (solid) everSolid = true;
        if (everSolid && solidPct <= 2 && Time.time - born > RippleTime + 0.5f) Crumble();
    }

    void Update()
    {
        if (crumbling) { TickCrumble(); return; }

        float wave = Mathf.Clamp01((Time.time - born) / RippleTime);
        for (int i = 0; i < segs.Count; i++)
        {
            Seg s = segs[i];
            if (wave < s.order) continue;
            if (!s.shown) { s.shown = true; s.t.gameObject.SetActive(true); }

            float lt = Mathf.Clamp01((wave - s.order) / 0.18f);
            float eased = 1f - Mathf.Pow(1f - lt, 3f);
            float h = Mathf.Lerp(0.15f, height, eased);
            s.col.enabled = solid && wave >= 1f;
            if (Mathf.Abs(h - s.lastH) > 0.01f) { ApplyHeight(s, h); s.lastH = h; }
        }
    }

    void ApplyHeight(Seg s, float wallH)
    {
        float segH = Mathf.Max(0.15f, wallH * s.variance);
        float frac = Mathf.Clamp01(segH / Mathf.Max(1f, maxH));

        s.col.size = new Vector3(s.w, segH, s.d);
        s.col.center = new Vector3(0f, segH * 0.5f, 0f);
        s.core.localScale = new Vector3(s.w * 0.68f, segH * 0.93f, s.d * 1.08f);

        float yK = Mathf.Lerp(0.30f, 1f, frac), xzK = Mathf.Lerp(0.78f, 1f, frac);
        for (int c = 0; c < s.chunks.Count; c++)
        {
            Chunk k = s.chunks[c];
            k.t.localPosition = new Vector3(k.off.x, k.tier * segH, k.off.z);
            k.t.localScale = new Vector3(k.baseScale.x * xzK, k.baseScale.y * yK, k.baseScale.z * xzK);
        }
    }

    /// <summary>The wall is gone on the owner's side: everything falls apart.</summary>
    public void Crumble()
    {
        if (crumbling) return;
        crumbling = true;
        crumbleAge = 0f;
        for (int i = 0; i < segs.Count; i++)
        {
            Seg s = segs[i];
            if (s.col != null) s.col.enabled = false;
            if (s.core != null) s.core.gameObject.SetActive(false);
            s.t.gameObject.SetActive(true);
            for (int c = 0; c < s.chunks.Count; c++)
            {
                Chunk k = s.chunks[c];
                k.t.SetParent(transform, true);
                Vector3 inward = centroid - k.t.position; inward.y = 0f;
                inward = inward.sqrMagnitude > 0.01f ? inward.normalized : Vector3.forward;
                k.vel = inward * UnityEngine.Random.Range(0.8f, 2.6f) + Vector3.up * UnityEngine.Random.Range(0.4f, 1.8f);
            }
        }
    }

    void TickCrumble()
    {
        crumbleAge += Time.deltaTime;
        float dt = Time.deltaTime;
        for (int i = 0; i < segs.Count; i++)
            for (int c = 0; c < segs[i].chunks.Count; c++)
            {
                Chunk k = segs[i].chunks[c];
                if (k.t == null) continue;
                k.vel += Vector3.down * (14.5f * dt);
                k.t.position += k.vel * dt;
                k.t.Rotate(k.axis, k.spin * dt, Space.Self);
                k.t.localScale *= Mathf.Max(0f, 1f - dt * 1.4f);
            }
        if (crumbleAge > 1.3f) Destroy(gameObject);
    }
}

/// <summary>Particle / mesh builders for the rebuilt ultimate visuals. Settings copied from the ultimate scripts.</summary>
public static class UltNetFx
{
    static Texture2D softTex;
    static Mesh boxMesh, stripMesh;

    public static GameObject Ghost(string name)
    {
        GameObject go = new GameObject(name);
        go.AddComponent<UltNetGhostTag>();
        return go;
    }

    public static void Dissolve(GameObject go, float after)
    {
        if (go == null) return;
        foreach (ParticleSystem ps in go.GetComponentsInChildren<ParticleSystem>())
        {
            var em = ps.emission;
            em.enabled = false;
        }
        foreach (Light l in go.GetComponentsInChildren<Light>()) l.enabled = false;
        UnityEngine.Object.Destroy(go, after);
    }

    // ------------------------------------------------------------------ materials

    static Texture2D SoftTex()
    {
        if (softTex != null) return softTex;
        const int size = 64;
        softTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        softTex.wrapMode = TextureWrapMode.Clamp;
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half + 0.5f) / half, dy = (y - half + 0.5f) / half;
                float edge = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                softTex.SetPixel(x, y, new Color(1f, 1f, 1f, edge * edge * (3f - 2f * edge)));
            }
        softTex.Apply();
        return softTex;
    }

    static Material Soft(UltNetGhostTag tag, Color color, bool additive)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        Material m = new Material(sh);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", additive ? 1f : 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        m.SetInt("_ZWrite", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        Texture2D t = SoftTex();
        m.SetTexture("_BaseMap", t);
        m.mainTexture = t;
        m.SetColor("_BaseColor", color);
        m.color = color;
        if (tag != null) tag.mats.Add(m);
        return m;
    }

    static Material Wind(UltNetGhostTag tag, Color color)
    {
        Shader s = Shader.Find("Gio/AirUltWindParticle");
        if (s == null) return Soft(tag, color, false);
        Material m = new Material(s);
        m.SetColor("_BaseColor", color);
        m.SetFloat("_UseCenterBand", 0f);
        if (tag != null) tag.mats.Add(m);
        return m;
    }

    // ------------------------------------------------------------------ meshes

    /// <summary>Unit box, pivot at the bottom centre, slightly tapered (matches the wall's inner core).</summary>
    public static Mesh BaseBox()
    {
        if (boxMesh != null) return boxMesh;
        Vector3[] c = new Vector3[8];
        for (int i = 0; i < 8; i++)
        {
            float x = (i & 1) == 0 ? -0.5f : 0.5f, y = (i & 2) == 0 ? 0f : 1f, z = (i & 4) == 0 ? -0.5f : 0.5f;
            float taper = Mathf.Lerp(1.06f, 0.84f, y);
            c[i] = new Vector3(x * taper, y, z * taper);
        }
        int[][] faces =
        {
            new[] { 0, 2, 3, 1 }, // -z
            new[] { 4, 5, 7, 6 }, // +z
            new[] { 0, 4, 6, 2 }, // -x
            new[] { 1, 3, 7, 5 }, // +x
            new[] { 2, 6, 7, 3 }, // top
            new[] { 0, 1, 5, 4 }  // bottom
        };
        List<Vector3> v = new List<Vector3>();
        List<int> t = new List<int>();
        foreach (int[] f in faces)
        {
            int b = v.Count;
            for (int k = 0; k < 4; k++) v.Add(c[f[k]]);
            t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3);
        }
        boxMesh = new Mesh { name = "UltNetBox" };
        boxMesh.SetVertices(v);
        boxMesh.SetTriangles(t, 0);
        boxMesh.RecalculateNormals();
        boxMesh.RecalculateBounds();
        return boxMesh;
    }

    static Mesh Strip()
    {
        if (stripMesh != null) return stripMesh;
        const int cols = 14, rows = 36;
        Vector3[] verts = new Vector3[(cols + 1) * (rows + 1)];
        Vector2[] uvs = new Vector2[verts.Length];
        int[] tris = new int[cols * rows * 6];
        int v = 0;
        for (int r = 0; r <= rows; r++)
            for (int c = 0; c <= cols; c++)
            {
                float tx = (float)c / cols, tz = (float)r / rows;
                verts[v] = new Vector3(tx - 0.5f, 0f, tz);
                uvs[v] = new Vector2(tx, tz);
                v++;
            }
        int t = 0, stride = cols + 1;
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                int bl = r * stride + c, br = bl + 1, tl = bl + stride, tr = tl + 1;
                tris[t++] = bl; tris[t++] = tl; tris[t++] = br;
                tris[t++] = tl; tris[t++] = tr; tris[t++] = br;
            }
        stripMesh = new Mesh { name = "UltNetLavaStrip" };
        stripMesh.vertices = verts;
        stripMesh.uv = uvs;
        stripMesh.triangles = tris;
        stripMesh.RecalculateNormals();
        stripMesh.RecalculateBounds();
        return stripMesh;
    }

    // ------------------------------------------------------------------ particle helpers

    static ParticleSystem NewPS(Transform parent, string name, Vector3 localPos)
    {
        GameObject g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = localPos;
        return g.AddComponent<ParticleSystem>();
    }

    static Gradient Grad(Color a, Color b, float peak1, float peak2)
    {
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peak1, 0.14f), new GradientAlphaKey(peak2, 0.82f), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    static Gradient FadeInOut(Color rgb, float peak)
    {
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(rgb, 0f), new GradientColorKey(rgb, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peak, 0.20f), new GradientAlphaKey(peak, 0.78f), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    static void CloudLayer(Transform root, string name, float y, Vector3 box, float lifeMin, float lifeMax,
                           float sizeMin, float sizeMax, int maxP, float rate, int burst, Gradient grad, Material mat)
    {
        ParticleSystem ps = NewPS(root, name, new Vector3(0f, y, 0f));
        var m = ps.main;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.20f, 0.65f);
        m.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.startColor = Color.white;
        m.maxParticles = maxP;
        var e = ps.emission;
        e.rateOverTime = rate;
        e.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, (short)burst) });
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = box;
        var c = ps.colorOverLifetime;
        c.enabled = true;
        c.color = grad;
        ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = mat;
    }

    static void RainLayer(Transform root, string name, Material mat, float cloudH, float wx, float wz, float rate, int maxP,
                          float spMin, float spMax, float szMin, float szMax, Vector3 rot)
    {
        ParticleSystem ps = NewPS(root, name, new Vector3(0f, cloudH - 0.8f, 0f));
        var m = ps.main;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.15f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(spMin, spMax);
        m.startSize = new ParticleSystem.MinMaxCurve(szMin, szMax);
        m.startColor = Color.white;
        m.maxParticles = maxP;
        var e = ps.emission;
        e.rateOverTime = rate;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(wx, wz, 0.5f);
        sh.rotation = rot;
        ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.045f;
        r.lengthScale = 6.5f;
        r.sharedMaterial = mat;
    }

    // ------------------------------------------------------------------ Fire / Water storm

    public static GameObject BuildStorm(ElementType el, Vector3 center, Vector2 size, Vector3 head, float cloudH)
    {
        GameObject root = Ghost("UltGhost_Storm_" + el);
        root.transform.position = center;
        UltNetGhostTag tag = root.GetComponent<UltNetGhostTag>();
        UltNetStorm fx = root.AddComponent<UltNetStorm>();

        Material cloudMat = Soft(tag, Color.white, false);
        Vector3 cbox = new Vector3(size.x * 1.15f, 1.8f, size.y * 1.15f);
        Vector3 bbox = new Vector3(size.x * 1.05f, 1.2f, size.y * 1.05f);

        if (el == ElementType.Fire)
        {
            CloudLayer(root.transform, "FireClouds_MainRed", cloudH, cbox, 6.5f, 10.5f, 7.5f, 13f, 380, 60f, 185,
                Grad(new Color(0.46f, 0.07f, 0.05f), new Color(0.28f, 0.04f, 0.03f), 0.94f, 0.90f), cloudMat);
            CloudLayer(root.transform, "FireClouds_BlackUnderbelly", cloudH - 1.1f, bbox, 6.0f, 9.5f, 6.5f, 11f, 240, 38f, 115,
                Grad(new Color(0.10f, 0.04f, 0.04f), new Color(0.05f, 0.04f, 0.04f), 0.90f, 0.86f), cloudMat);

            Material emberMat = Soft(tag, new Color(1f, 0.45f, 0.08f, 0.9f), true);
            ParticleSystem em = NewPS(root.transform, "FallingFireEmbers", new Vector3(0f, cloudH - 1.2f, 0f));
            var m = em.main;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            m.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.8f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 6.0f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            m.startColor = Color.white;
            m.maxParticles = 450;
            var e = em.emission; e.rateOverTime = 140f;
            var sh = em.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(size.x, size.y, 0.5f);
            sh.rotation = new Vector3(90f, 0f, 0f);
            var nz = em.noise; nz.enabled = true; nz.strength = 0.9f; nz.frequency = 0.8f;
            ParticleSystemRenderer r = em.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = emberMat;

            LavaRipples(fx, root.transform, tag, center, size, head);
        }
        else
        {
            CloudLayer(root.transform, "StormClouds_Main", cloudH, cbox, 6.5f, 10.5f, 7.5f, 13f, 380, 60f, 185,
                Grad(new Color(0.58f, 0.62f, 0.68f), new Color(0.45f, 0.49f, 0.55f), 0.92f, 0.88f), cloudMat);
            CloudLayer(root.transform, "StormClouds_Underbelly", cloudH - 1.1f, bbox, 6.0f, 9.5f, 6.5f, 11f, 240, 38f, 115,
                Grad(new Color(0.42f, 0.46f, 0.52f), new Color(0.32f, 0.36f, 0.42f), 0.88f, 0.84f), cloudMat);

            Material rainMat = Soft(tag, new Color(0.82f, 0.92f, 1f, 0.52f), false);
            RainLayer(root.transform, "HeavyRain_Main", rainMat, cloudH, size.x, size.y, 1100f, 1900, 19f, 25f, 0.032f, 0.055f, new Vector3(90f, 0f, 0f));
            RainLayer(root.transform, "HeavyRain_Sheets", rainMat, cloudH, size.x * 1.15f, size.y * 1.15f, 650f, 1100, 15f, 21f, 0.025f, 0.045f, new Vector3(94f, 0f, 4f));

            ParticleSystem mist = NewPS(root.transform, "RainGroundMist", new Vector3(0f, 0.12f, 0f));
            var m = mist.main;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.50f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.1f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.36f);
            m.startColor = new Color(0.78f, 0.88f, 1f, 0.28f);
            m.maxParticles = 360;
            var e = mist.emission; e.rateOverTime = 260f;
            var sh = mist.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(size.x * 0.95f, 0.1f, size.y * 0.95f);
            ParticleSystemRenderer r = mist.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = rainMat;
        }
        return root;
    }

    static float EdgeDist(Vector3 o, Vector3 d, Vector3 c, Vector2 s)
    {
        float hx = s.x * 0.48f, hz = s.y * 0.48f, best = float.MaxValue;
        if (Mathf.Abs(d.x) > 1e-4f) { float t = ((d.x > 0f ? c.x + hx : c.x - hx) - o.x) / d.x; if (t > 0f) best = Mathf.Min(best, t); }
        if (Mathf.Abs(d.z) > 1e-4f) { float t = ((d.z > 0f ? c.z + hz : c.z - hz) - o.z) / d.z; if (t > 0f) best = Mathf.Min(best, t); }
        return best == float.MaxValue ? Mathf.Max(4f, s.y * 0.5f) : best;
    }

    static void LavaRipples(UltNetStorm fx, Transform root, UltNetGhostTag tag, Vector3 center, Vector2 size, Vector3 head)
    {
        Mesh strip = Strip();
        Shader rs = Shader.Find("Gio/FireUltLavaRipple");
        Vector3 floor = new Vector3(head.x, center.y + 0.02f, head.z);
        for (int i = 0; i < 8; i++)
        {
            float ang = (i / 8f) * 360f + UnityEngine.Random.Range(-14f, 14f);
            Vector3 dir = Quaternion.Euler(0f, ang, 0f) * Vector3.forward;
            float len = Mathf.Clamp(EdgeDist(floor, dir, center, size) * UnityEngine.Random.Range(0.75f, 0.96f), 5f, 31f);

            GameObject r = new GameObject("LavaGroundRipple_" + i);
            r.transform.SetParent(root, true);
            r.transform.position = floor;
            r.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            r.transform.localScale = new Vector3(2.15f * UnityEngine.Random.Range(0.85f, 1.2f), 1f, len);
            r.AddComponent<MeshFilter>().sharedMesh = strip;
            MeshRenderer mr = r.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            Material mat;
            if (rs != null)
            {
                mat = new Material(rs);
                mat.SetFloat("_Growth", 0f);
                mat.SetFloat("_FadeOut", 0f);
                mat.SetFloat("_CrackSeed", i * 7.31f + UnityEngine.Random.Range(0f, 3.5f));
                fx.ripples.Add(mat);
                tag.mats.Add(mat);
            }
            else mat = Soft(tag, new Color(1f, 0.35f, 0.04f, 0.85f), false);
            mr.sharedMaterial = mat;
        }
    }

    // ------------------------------------------------------------------ Air: wind shield + waiting cloud

    public static GameObject BuildWindShield(Vector3 pos, float radius)
    {
        GameObject root = Ghost("UltGhost_WindShield");
        root.transform.position = pos;
        UltNetGhostTag tag = root.GetComponent<UltNetGhostTag>();

        GameObject lg = new GameObject("ShieldFrostyBlueLight");
        lg.transform.SetParent(root.transform, false);
        lg.transform.localPosition = Vector3.up * 0.35f;
        Light l = lg.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(0.55f, 0.88f, 1f);
        l.range = radius * 3.4f;
        l.intensity = 4f;
        l.shadows = LightShadows.None;

        Material shellMat = Wind(tag, new Color(0.84f, 0.95f, 1f, 0.72f));
        ParticleSystem shell = NewPS(root.transform, "VFX_WindSphereShell", Vector3.zero);
        var sm = shell.main;
        sm.simulationSpace = ParticleSystemSimulationSpace.Local;
        sm.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.2f);
        sm.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.15f);
        sm.startSize = new ParticleSystem.MinMaxCurve(0.95f, 1.60f);
        sm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        sm.startColor = new Color(0.86f, 0.96f, 1f, 1f);
        sm.maxParticles = 340;
        var se = shell.emission;
        se.rateOverTime = 165f;
        se.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, (short)145) });
        var ss = shell.shape;
        ss.shapeType = ParticleSystemShapeType.Sphere;
        ss.radius = radius;
        ss.radiusThickness = 0.06f;
        var sv = shell.velocityOverLifetime;
        sv.enabled = true;
        sv.orbitalY = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
        sv.orbitalX = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
        var sc = shell.colorOverLifetime;
        sc.enabled = true;
        sc.color = FadeInOut(new Color(0.78f, 0.93f, 1f), 0.88f);
        shell.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.Billboard;
        shell.GetComponent<ParticleSystemRenderer>().sharedMaterial = shellMat;

        Material streakMat = Wind(tag, new Color(0.68f, 0.91f, 1f, 0.8f));
        ParticleSystem streak = NewPS(root.transform, "VFX_WindSphereStreaks", Vector3.zero);
        var tm = streak.main;
        tm.simulationSpace = ParticleSystemSimulationSpace.Local;
        tm.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
        tm.startSpeed = new ParticleSystem.MinMaxCurve(0.10f, 0.25f);
        tm.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.65f);
        tm.startColor = new Color(0.74f, 0.93f, 1f, 1f);
        tm.maxParticles = 240;
        var te = streak.emission;
        te.rateOverTime = 130f;
        te.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, (short)90) });
        var ts = streak.shape;
        ts.shapeType = ParticleSystemShapeType.Sphere;
        ts.radius = radius * 1.02f;
        ts.radiusThickness = 0.04f;
        var tv = streak.velocityOverLifetime;
        tv.enabled = true;
        tv.orbitalY = new ParticleSystem.MinMaxCurve(2.4f, 3.8f);
        tv.orbitalZ = new ParticleSystem.MinMaxCurve(-0.8f, 0.8f);
        var tc = streak.colorOverLifetime;
        tc.enabled = true;
        tc.color = FadeInOut(new Color(0.62f, 0.89f, 1f), 0.95f);
        ParticleSystemRenderer tr = streak.GetComponent<ParticleSystemRenderer>();
        tr.renderMode = ParticleSystemRenderMode.Stretch;
        tr.velocityScale = 0.18f;
        tr.lengthScale = 2.9f;
        tr.sharedMaterial = streakMat;
        return root;
    }

    public static GameObject BuildAirCloud(Vector3 pos)
    {
        GameObject go = Ghost("UltGhost_AirCloud");
        go.transform.position = pos;
        UltNetGhostTag tag = go.GetComponent<UltNetGhostTag>();
        Material mat = Wind(tag, new Color(0.76f, 0.88f, 0.98f, 0.90f));

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var m = ps.main;
        m.simulationSpace = ParticleSystemSimulationSpace.Local;
        m.startLifetime = new ParticleSystem.MinMaxCurve(3.0f, 5.0f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.75f);
        m.startSize = new ParticleSystem.MinMaxCurve(4.2f, 7.2f);
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.startColor = new Color(0.72f, 0.86f, 0.96f, 1f);
        m.maxParticles = 120;
        var e = ps.emission;
        e.rateOverTime = 36f;
        e.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, (short)55) });
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Donut;
        sh.radius = 3.2f;
        sh.donutRadius = 1.8f;
        sh.rotation = new Vector3(90f, 0f, 0f);
        var v = ps.velocityOverLifetime;
        v.enabled = true;
        v.orbitalY = new ParticleSystem.MinMaxCurve(1.6f, 2.8f);
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = mat;
        return go;
    }
}