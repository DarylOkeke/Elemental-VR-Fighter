using System;
using Photon.Pun;
using UnityEngine;
using UnityEngine.Rendering;

public enum ReplicaKind { Projectile = 0, Shield = 1, Zone = 2 }

/// <summary>
/// Network mirror of a local spell object. The OWNER binds it to the real object and streams position /
/// rotation / scale; everyone else renders a simple element-coloured stand-in:
///  - Projectile: glowing sphere + trail (no collider - damage is decided on the attacker's client)
///  - Shield: translucent slab WITH a collider, so the attacker's orbs/beams hit it; damage is forwarded
///            to the owner, who applies it to the real shield
///  - Zone: translucent column marking an ultimate's damage area
/// </summary>
public class NetSpellReplica : MonoBehaviourPun, IPunObservable, IPunInstantiateMagicCallback
{
    private ReplicaKind kind;
    private ElementType element;
    private float radius;

    // owner side
    private Transform srcTransform;
    private Func<Vector3> srcPosition;
    private Func<bool> srcAlive;
    private Func<bool> srcHardened;
    private IDamageable realShield;
    private bool destroyRequested;

    // streamed state
    private Vector3 netPos;
    private Quaternion netRot = Quaternion.identity;
    private Vector3 netScale = Vector3.one;
    private bool netHard;
    private bool hasState;

    // remote visuals
    private Material mat;
    private Color baseColor;
    private float baseAlpha;
    private bool shownHard;

    public void OnPhotonInstantiate(PhotonMessageInfo info)
    {
        object[] d = info.photonView.InstantiationData;
        kind = (ReplicaKind)Convert.ToInt32(d[0]);
        element = (ElementType)Convert.ToInt32(d[1]);
        radius = Convert.ToSingle(d[2]);

        if (!photonView.IsMine)
        {
            BuildRemoteVisual();
        }
    }

    private void OnDestroy()
    {
        SpellNet.Forget(this);
    }

    // ------------------------------------------------------------------ owner side

    public void BindTransform(Transform t) { srcTransform = t; }

    public void BindShield(Transform t, IDamageable real, Func<bool> hardened)
    {
        srcTransform = t;
        realShield = real;
        srcHardened = hardened;
    }

    public void BindZone(Func<Vector3> position, Func<bool> alive)
    {
        srcPosition = position;
        srcAlive = alive;
    }

    private void Update()
    {
        if (photonView.IsMine) OwnerUpdate(); else RemoteUpdate();
    }

    private void OwnerUpdate()
    {
        bool alive = kind == ReplicaKind.Zone
            ? (srcAlive != null && srcAlive())
            : (srcTransform != null);

        if (!alive)
        {
            if (!destroyRequested)
            {
                destroyRequested = true;
                PhotonNetwork.Destroy(gameObject);
            }
            return;
        }

        if (kind == ReplicaKind.Zone)
        {
            netPos = srcPosition();
            netRot = Quaternion.identity;
            netScale = new Vector3(radius * 2f, 2f, radius * 2f);   // 4 m tall column (cylinder is 2 m at scale 1)
        }
        else
        {
            netPos = srcTransform.position;
            netRot = srcTransform.rotation;
            netScale = srcTransform.lossyScale;
        }

        if (kind == ReplicaKind.Shield && srcHardened != null)
        {
            netHard = srcHardened();
        }
    }

    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting)
        {
            stream.SendNext(netPos);
            stream.SendNext(netRot);
            stream.SendNext(netScale);
            stream.SendNext(netHard);
        }
        else
        {
            netPos = (Vector3)stream.ReceiveNext();
            netRot = (Quaternion)stream.ReceiveNext();
            netScale = (Vector3)stream.ReceiveNext();
            netHard = (bool)stream.ReceiveNext();

            if (!hasState)
            {
                hasState = true;
                transform.SetPositionAndRotation(netPos, netRot);
                transform.localScale = netScale;
            }
        }
    }

    // ------------------------------------------------------------------ remote side

    private void RemoteUpdate()
    {
        if (!hasState)
        {
            return;
        }

        float k = 1f - Mathf.Exp(-18f * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, netPos, k);
        transform.rotation = Quaternion.Slerp(transform.rotation, netRot, k);
        transform.localScale = Vector3.Lerp(transform.localScale, netScale, k);

        if (kind == ReplicaKind.Shield && mat != null && netHard != shownHard)
        {
            shownHard = netHard;
            Color c = shownHard ? Color.Lerp(baseColor, Color.white, 0.45f) : baseColor;
            c.a = shownHard ? Mathf.Min(1f, baseAlpha + 0.25f) : baseAlpha;
            SetColor(mat, c);
        }
    }

    private void BuildRemoteVisual()
    {
        baseColor = ElementColor(element);
        baseAlpha = kind == ReplicaKind.Projectile ? 0.95f : 0.35f;

        PrimitiveType prim = kind == ReplicaKind.Projectile ? PrimitiveType.Sphere
            : kind == ReplicaKind.Shield ? PrimitiveType.Cube
            : PrimitiveType.Cylinder;

        GameObject visual = GameObject.CreatePrimitive(prim);
        visual.name = "ReplicaVisual_" + kind;
        visual.transform.SetParent(transform, false);

        Collider col = visual.GetComponent<Collider>();
        if (kind == ReplicaKind.Shield)
        {
            col.isTrigger = false;   // orbs ignore trigger colliders
            visual.AddComponent<ReplicaShieldProxy>().Init(this);
        }
        else
        {
            Destroy(col);
        }

        mat = MakeUnlit(baseColor, baseAlpha);
        Renderer rend = visual.GetComponent<Renderer>();
        rend.sharedMaterial = mat;
        rend.shadowCastingMode = ShadowCastingMode.Off;
        rend.receiveShadows = false;

        if (kind == ReplicaKind.Zone)
        {
            visual.transform.localPosition = Vector3.up;   // column rises from the ground point
        }
        else if (kind == ReplicaKind.Projectile)
        {
            TrailRenderer trail = visual.AddComponent<TrailRenderer>();
            trail.time = 0.25f;
            trail.startWidth = 0.14f;
            trail.endWidth = 0f;
            trail.sharedMaterial = mat;
        }
    }

    // ------------------------------------------------------------------ shield damage forwarding

    public void ForwardShieldDamage(float amount, ElementType el)
    {
        if (photonView.IsMine || amount <= 0f)
        {
            return;
        }
        photonView.RPC(nameof(RPC_ShieldDamage), photonView.Owner, amount, (int)el);
    }

    [PunRPC]
    private void RPC_ShieldDamage(float amount, int el)
    {
        if (!photonView.IsMine || realShield == null)
        {
            return;
        }
        if (realShield is UnityEngine.Object o && o == null)
        {
            return;   // the real shield is already gone
        }
        realShield.TakeDamage(amount, (ElementType)el, null);
    }

    // ------------------------------------------------------------------ helpers

    private static Color ElementColor(ElementType e)
    {
        switch (e)
        {
            case ElementType.Fire: return new Color(1.00f, 0.35f, 0.10f);
            case ElementType.Water: return new Color(0.15f, 0.60f, 1.00f);
            case ElementType.Earth: return new Color(0.45f, 0.72f, 0.28f);
            case ElementType.Air: return new Color(0.85f, 0.96f, 1.00f);
            default: return Color.white;
        }
    }

    private static Material MakeUnlit(Color color, float alpha)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");

        Material m = new Material(shader);
        if (alpha < 0.99f && m.HasProperty("_Surface"))
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        color.a = alpha;
        SetColor(m, color);
        return m;
    }

    private static void SetColor(Material m, Color c)
    {
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        m.color = c;
    }
}

/// <summary>Lives on the remote shield stand-in. Batches damage and forwards it to the shield's owner.</summary>
public class ReplicaShieldProxy : MonoBehaviour, IDamageable, IShield
{
    private NetSpellReplica replica;
    private float accumulated;
    private ElementType lastElement;
    private float lastFlush;

    public void Init(NetSpellReplica owner) { replica = owner; }

    public void TakeDamage(float damage, ElementType element, GameObject attacker)
    {
        if (replica == null || damage <= 0f) return;
        accumulated += damage;
        lastElement = element;
    }

    private void Update()
    {
        if (accumulated > 0f && replica != null && Time.time - lastFlush >= 0.05f)
        {
            lastFlush = Time.time;
            float amount = accumulated;
            accumulated = 0f;
            replica.ForwardShieldDamage(amount, lastElement);
        }
    }
}
