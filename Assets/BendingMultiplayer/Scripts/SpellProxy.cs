using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

/// <summary>
/// Networked stand-in for a locally simulated spell.
///  - Owner: follows the real projectile/shield/zone and streams its pose; destroys itself when the source dies.
///  - Everyone else: shows a simple visual; shield proxies also get a collider that forwards damage to the owner,
///    who applies it to the real shield (so enemy orbs actually hit your shield).
/// </summary>
public class SpellProxy : MonoBehaviourPun, IPunObservable, IPunInstantiateMagicCallback
{
    public enum Kind { Projectile = 0, Shield = 1, Zone = 2 }

    static readonly List<SpellProxy> mine = new List<SpellProxy>();
    static readonly Dictionary<PrimitiveType, Mesh> meshes = new Dictionary<PrimitiveType, Mesh>();

    Kind kind;
    ElementType element;
    float radius;

    // owner side
    Transform source;
    IDamageable shieldTarget;
    Func<bool> hardened, zoneAlive;
    Func<Vector3> zonePos;
    bool bound, hardNow;

    // remote side
    Vector3 netPos, netScale = Vector3.one;
    Quaternion netRot = Quaternion.identity;
    bool netHard, got, lastHard;
    Transform visual;
    Renderer rend;
    Color baseColor;

    public void OnPhotonInstantiate(PhotonMessageInfo info)
    {
        object[] d = info.photonView.InstantiationData;
        kind = (Kind)(int)d[0];
        element = (ElementType)(int)d[1];
        radius = (float)d[2];

        if (photonView.IsMine) { mine.Add(this); return; }
        BuildRemote();
    }

    public void Bind(Transform src, IDamageable shield, Func<bool> hard, Func<Vector3> zPos, Func<bool> zAlive)
    {
        source = src; shieldTarget = shield; hardened = hard; zonePos = zPos; zoneAlive = zAlive;
        bound = true;
    }

    void OnDestroy() { mine.Remove(this); }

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

        float t = 1f - Mathf.Exp(-25f * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, netPos, t);
        transform.rotation = Quaternion.Slerp(transform.rotation, netRot, t);
        transform.localScale = Vector3.Lerp(transform.localScale, netScale, t);

        if (kind == Kind.Shield && rend != null && netHard != lastHard)
        {
            lastHard = netHard;
            Color c = baseColor; c.a = netHard ? 0.75f : 0.4f;
            rend.material.color = c;
        }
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
            netPos = (Vector3)stream.ReceiveNext();
            netRot = (Quaternion)stream.ReceiveNext();
            netScale = (Vector3)stream.ReceiveNext();
            netHard = (bool)stream.ReceiveNext();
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
        GameObject v = visual.gameObject;

        switch (kind)
        {
            case Kind.Projectile:
            {
                v.AddComponent<MeshFilter>().sharedMesh = Mesh(PrimitiveType.Sphere);
                rend = v.AddComponent<MeshRenderer>();
                rend.material = Mat(baseColor);
                TrailRenderer tr = v.AddComponent<TrailRenderer>();
                tr.time = 0.25f; tr.widthMultiplier = 0.1f; tr.material = Mat(baseColor);
                Color end = baseColor; end.a = 0f;
                tr.startColor = baseColor; tr.endColor = end;
                break;
            }
            case Kind.Shield:
            {
                v.AddComponent<MeshFilter>().sharedMesh = Mesh(PrimitiveType.Sphere);
                rend = v.AddComponent<MeshRenderer>();
                Color c = baseColor; c.a = 0.4f;
                rend.material = Mat(c);
                BoxCollider box = gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(0.85f, 0.95f, 0.85f);
                Rigidbody rb = gameObject.AddComponent<Rigidbody>();
                rb.isKinematic = true; rb.useGravity = false;
                RemoteDamageable rd = gameObject.AddComponent<RemoteDamageable>();
                rd.countsAsDealt = false;
                break;
            }
            default: // Zone: translucent disc marking the impact/hazard area
            {
                v.AddComponent<MeshFilter>().sharedMesh = Mesh(PrimitiveType.Cylinder);
                rend = v.AddComponent<MeshRenderer>();
                Color c = baseColor; c.a = 0.35f;
                rend.material = Mat(c);
                visual.localScale = new Vector3(Mathf.Max(0.2f, radius * 2f), 0.02f, Mathf.Max(0.2f, radius * 2f));
                break;
            }
        }
        visual.gameObject.SetActive(false); // until first data arrives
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

    static Material Mat(Color c)
    {
        Shader s = Shader.Find("Sprites/Default");
        Material m = new Material(s);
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
