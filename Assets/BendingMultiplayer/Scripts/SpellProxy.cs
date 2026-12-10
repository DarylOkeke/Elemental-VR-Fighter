using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

/// <summary>
/// Networked stand-in for a locally simulated spell.
///  - Owner: follows the real object (projectile / shield / any spawned effect / zone) and streams its pose.
///  - Everyone else: shows the SAME prefab the owner is using (looked up by name in SpellVisualLibrary, with scripts and
///    physics stripped). If the prefab isn't in the library it falls back to a simple glowing shape.
///  - Shield proxies also get a collider that forwards damage to the owner, who applies it to the real shield.
/// </summary>
public class SpellProxy : MonoBehaviourPun, IPunObservable, IPunInstantiateMagicCallback
{
    public enum Kind { Projectile = 0, Shield = 1, Zone = 2, Visual = 3 }

    /// <summary>Assigned on the prefab by the setup menu; keeps the fallback shader in builds.</summary>
    public Material spellMaterial;

    static readonly List<SpellProxy> mine = new List<SpellProxy>();
    static readonly Dictionary<PrimitiveType, Mesh> meshes = new Dictionary<PrimitiveType, Mesh>();
    static readonly Dictionary<int, int> fullVisualsByOwner = new Dictionary<int, int>();

    public static int MineCount { get { return mine.Count; } }
    public static int RemoteCount { get; private set; }

    Kind kind;
    ElementType element;
    float radius;
    string visualKey = "";
    bool isRemote, usesPrefab;
    int ownerActor;

    // owner side
    Transform source;
    IDamageable shieldTarget;
    Func<bool> hardened, zoneAlive;
    Func<Vector3> zonePos;
    bool bound, hardNow;

    // remote side
    Vector3 netPos, netScale = Vector3.one, netVel;
    Quaternion netRot = Quaternion.identity;
    bool netHard, got, lastHard;
    double lastSent;
    float recvTime;
    Transform visual;
    Renderer rend;
    Color baseColor;
    SpellFxRemote.WallView wall;

    public void OnPhotonInstantiate(PhotonMessageInfo info)
    {
        object[] d = info.photonView.InstantiationData;
        kind = (Kind)(int)d[0];
        element = (ElementType)(int)d[1];
        radius = (float)d[2];
        visualKey = d.Length > 3 && d[3] is string ? (string)d[3] : "";

        if (photonView.IsMine) { mine.Add(this); return; }
        isRemote = true;
        ownerActor = photonView.OwnerActorNr;
        RemoteCount++;
        BuildRemote();
    }

    public void Bind(Transform src, IDamageable shield, Func<bool> hard, Func<Vector3> zPos, Func<bool> zAlive)
    {
        source = src; shieldTarget = shield; hardened = hard; zonePos = zPos; zoneAlive = zAlive;
        bound = true;
    }

    void OnDestroy()
    {
        mine.Remove(this);
        if (isRemote)
        {
            RemoteCount--;
            if (usesPrefab) AddFullVisual(ownerActor, -1);
        }
    }

    static void AddFullVisual(int actor, int delta)
    {
        int n;
        fullVisualsByOwner.TryGetValue(actor, out n);
        fullVisualsByOwner[actor] = Mathf.Max(0, n + delta);
    }

    static bool OwnerHasFullVisuals(int actor)
    {
        int n;
        return fullVisualsByOwner.TryGetValue(actor, out n) && n > 0;
    }

    public static void DestroyAllMine()
    {
        foreach (SpellProxy p in new List<SpellProxy>(mine))
        {
            if (p == null) continue;
            if (p.kind != Kind.Zone && p.source != null) Destroy(p.source.gameObject);
            if (p.photonView.IsMine) PhotonNetwork.Destroy(p.gameObject);
        }
        mine.Clear();
    }

    // ---------------------------------------------------------------- update

    void Update()
    {
        if (photonView.IsMine) { OwnerTick(); return; }
        if (!got) return;

        Vector3 target = netPos;
        if (kind == Kind.Projectile || kind == Kind.Visual) target += netVel * Mathf.Min(0.25f, Time.time - recvTime);

        float t = 1f - Mathf.Exp(-25f * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, target, t);
        transform.rotation = Quaternion.Slerp(transform.rotation, netRot, t);
        bool clamp = kind == Kind.Projectile && !usesPrefab; // only the placeholder ball needs a minimum size
        Vector3 sc = clamp ? Vector3.Max(netScale, Vector3.one * 0.12f) : netScale;
        transform.localScale = Vector3.Lerp(transform.localScale, sc, t);

        if (kind == Kind.Shield && netHard != lastHard)
        {
            lastHard = netHard;
            if (wall != null) wall.SetHard(netHard);
            else if (rend != null)
            {
                Color c = baseColor; c.a = netHard ? 0.75f : 0.4f;
                rend.material.color = c;
            }
        }
        // the placeholder column for beams/tornadoes steps aside once the owner's real effects are mirrored
        if (kind == Kind.Zone && !usesPrefab && rend != null) rend.enabled = !OwnerHasFullVisuals(ownerActor);
    }

    void OwnerTick()
    {
        if (!bound) return;
        if (kind == Kind.Zone)
        {
            if (zoneAlive == null || !zoneAlive() || zonePos == null) { Kill(); return; }
            transform.position = zonePos();
            return;
        }
        if (source == null) { Kill(); return; }
        transform.SetPositionAndRotation(source.position, source.rotation);
        transform.localScale = source.lossyScale;
        hardNow = hardened != null && hardened();
    }

    void Kill() { if (photonView.IsMine) PhotonNetwork.Destroy(gameObject); }

    // ---------------------------------------------------------------- network

    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting)
        {
            stream.SendNext(transform.position);
            stream.SendNext(transform.rotation);
            stream.SendNext(transform.localScale);
            stream.SendNext(hardNow);
        }
        else
        {
            Vector3 p = (Vector3)stream.ReceiveNext();
            netRot = (Quaternion)stream.ReceiveNext();
            netScale = (Vector3)stream.ReceiveNext();
            netHard = (bool)stream.ReceiveNext();

            double sent = info.SentServerTime;
            if (lastSent > 0 && sent > lastSent)
            {
                float dt = (float)(sent - lastSent);
                if (dt > 0.005f && dt < 1f) netVel = (p - netPos) / dt;
            }
            lastSent = sent;
            recvTime = Time.time;
            netPos = p;

            if (!got)
            {
                got = true;
                transform.SetPositionAndRotation(netPos, netRot);
                transform.localScale = netScale;
                if (visual != null) visual.gameObject.SetActive(true);
            }
        }
    }

    /// <summary>Runs on the owner: damage that other players dealt to our shield proxy.</summary>
    [PunRPC]
    void RPC_RemoteDamage(float amount, int el, int attackerActor)
    {
        if (!photonView.IsMine || shieldTarget == null) return;
        shieldTarget.TakeDamage(amount, (ElementType)el, null);
    }

    // ---------------------------------------------------------------- remote visuals

    void BuildRemote()
    {
        baseColor = ColorOf(element);
        visual = new GameObject("Visual").transform;
        visual.SetParent(transform, false);
        bool showNow = false;

        // 1) the real thing: same prefab the owner's bending script spawned
        GameObject prefab = SpellVisualLibrary.Find(visualKey);
        if (prefab != null)
        {
            GameObject inst = SpellVisualClone.Make(prefab);
            if (inst != null)
            {
                inst.transform.SetParent(visual, false);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;
                SpellVisualClone.Begin(inst);
                if (kind == Kind.Projectile) SpellFxRemote.AttachProjectile(inst, element);
                usesPrefab = true;
                AddFullVisual(ownerActor, 1);
            }
        }

        // 2) placeholders when the prefab is unknown
        switch (kind)
        {
            case Kind.Projectile:
                if (!usesPrefab)
                {
                    visual.gameObject.AddComponent<MeshFilter>().sharedMesh = Mesh(PrimitiveType.Sphere);
                    rend = visual.gameObject.AddComponent<MeshRenderer>();
                    rend.material = Mat(baseColor);
                    TrailRenderer tr = visual.gameObject.AddComponent<TrailRenderer>();
                    tr.time = 0.3f; tr.widthMultiplier = 0.14f; tr.material = Mat(baseColor);
                    Color end = baseColor; end.a = 0f;
                    tr.startColor = baseColor; tr.endColor = end;
                    netPos = transform.position; netRot = transform.rotation; netScale = Vector3.one * 0.2f;
                    transform.localScale = netScale;
                    got = true; showNow = true;
                }
                break;

            case Kind.Shield:
                {
                    if (!usesPrefab)
                    {
                        wall = SpellFxRemote.BuildWall(visual, element);
                        if (wall == null)
                        {
                            visual.gameObject.AddComponent<MeshFilter>().sharedMesh = Mesh(PrimitiveType.Sphere);
                            rend = visual.gameObject.AddComponent<MeshRenderer>();
                            Color c = baseColor; c.a = 0.4f;
                            rend.material = Mat(c);
                        }
                    }
                    // collider + damage forwarding always, so enemy orbs hit this shield
                    BoxCollider box = gameObject.AddComponent<BoxCollider>();
                    box.isTrigger = false;
                    box.size = element == ElementType.Earth ? new Vector3(1f, 1f, 1.15f) : new Vector3(0.85f, 0.95f, 0.85f);
                    Debug.Log("[SpellProxy] remote " + element + " wall from actor " + ownerActor);
                    Rigidbody rb = gameObject.AddComponent<Rigidbody>();
                    rb.isKinematic = true; rb.useGravity = false;
                    RemoteDamageable rd = gameObject.AddComponent<RemoteDamageable>();
                    rd.countsAsDealt = false;
                    break;
                }

            case Kind.Zone:
                if (!usesPrefab)
                {
                    visual.gameObject.AddComponent<MeshFilter>().sharedMesh = Mesh(PrimitiveType.Cylinder);
                    rend = visual.gameObject.AddComponent<MeshRenderer>();
                    Color c = baseColor; c.a = 0.3f;
                    rend.material = Mat(c);
                    float d = Mathf.Max(0.3f, radius * 2f);
                    visual.localScale = new Vector3(d, 1.1f, d);
                    visual.localPosition = new Vector3(0f, 1.1f, 0f);
                    netPos = transform.position; netRot = Quaternion.identity; netScale = Vector3.one;
                    got = true; showNow = true;
                }
                break;

            default: // Kind.Visual: nothing to show without the prefab
                break;
        }
        visual.gameObject.SetActive(showNow);
    }

    static Mesh Mesh(PrimitiveType t)
    {
        Mesh m;
        if (meshes.TryGetValue(t, out m) && m != null) return m;
        GameObject g = GameObject.CreatePrimitive(t);
        m = g.GetComponent<MeshFilter>().sharedMesh;
        Destroy(g);
        meshes[t] = m;
        return m;
    }

    Material Mat(Color c)
    {
        Material m;
        if (spellMaterial != null) m = new Material(spellMaterial);
        else
        {
            Shader s = Shader.Find("Sprites/Default");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) s = Shader.Find("Unlit/Color");
            if (s == null) s = Shader.Find("Standard");
            m = new Material(s);
        }
        m.color = c;
        return m;
    }

    static Color ColorOf(ElementType e)
    {
        switch (e)
        {
            case ElementType.Fire: return new Color(1f, 0.45f, 0.1f, 1f);
            case ElementType.Water: return new Color(0.3f, 0.6f, 1f, 1f);
            case ElementType.Earth: return new Color(0.55f, 0.38f, 0.2f, 1f);
            default: return new Color(0.85f, 0.95f, 1f, 1f);
        }
    }
}