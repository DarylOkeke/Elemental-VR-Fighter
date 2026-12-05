using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

/// Builds the visible avatar from data.
///  - On the NetworkedPlayer prefab: reads the OWNER's Photon player properties, so a change on one client
///    (new avatar prefab, hat, slider...) updates on every client.
///  - With isLocalPreview = true (lobby): reads AvatarProfile.Current and drives the avatar with YOUR real head and
///    hands. Its head/hat/glasses are on layer 31, which only the lobby mirror camera renders, so you see your whole
///    avatar in the mirror without the head blocking your own view. With no avatar models registered yet, a simple
///    stand-in body is shown instead.
public class AvatarAppearance : MonoBehaviourPunCallbacks
{
    public const int MirrorLayer = 31;

    [SerializeField] AvatarVariant[] variantPrefabs;   // the selectable avatars
    [SerializeField] Transform modelRoot;
    [SerializeField] bool isLocalPreview;

    AvatarVariant current;
    int currentIndex = -1;
    NetworkedAvatar net;
    GameObject standIn;

    public int VariantCount => variantPrefabs != null ? variantPrefabs.Length : 0;

    void Awake() { net = GetComponent<NetworkedAvatar>(); }

    public override void OnEnable()
    {
        base.OnEnable();
        AvatarProfile.Changed += OnProfileChanged;
    }

    public override void OnDisable()
    {
        base.OnDisable();
        AvatarProfile.Changed -= OnProfileChanged;
    }

    void Start()
    {
        if (isLocalPreview)
        {
            AvatarProfile.Load();
            var rig = LocalRigReferences.Instance;           // your own camera must not draw the mirror-only layer
            if (rig != null && rig.head != null)
            {
                var cam = rig.head.GetComponent<Camera>();
                if (cam) cam.cullingMask &= ~(1 << MirrorLayer);
            }
        }
        Apply();
    }

    void OnProfileChanged() { if (isLocalPreview) Apply(); }

    public override void OnPlayerPropertiesUpdate(Player target, Hashtable changed)
    {
        if (!isLocalPreview && photonView.Owner != null && target == photonView.Owner) Apply();
    }

    void Apply()
    {
        if (variantPrefabs == null || variantPrefabs.Length == 0)        // no avatar models registered yet
        {
            if (isLocalPreview && standIn == null)
            {
                standIn = new GameObject("PreviewStandIn");
                standIn.transform.SetParent(transform, false);
                standIn.AddComponent<PreviewStandIn>();
            }
            return;
        }
        if (standIn != null) { Destroy(standIn); standIn = null; }

        AvatarData d = isLocalPreview ? AvatarProfile.Current : AvatarData.FromProps(photonView.Owner?.CustomProperties);
        int idx = Mathf.Clamp(d.avatar, 0, variantPrefabs.Length - 1);

        if (current == null || currentIndex != idx)
        {
            if (current) Destroy(current.gameObject);
            current = Instantiate(variantPrefabs[idx], modelRoot);
            current.transform.localPosition = Vector3.zero;
            current.transform.localRotation = Quaternion.identity;
            currentIndex = idx;
            if (isLocalPreview) Debug.Log($"[Avatar] preview now shows avatar {idx + 1} of {variantPrefabs.Length}: '{variantPrefabs[idx].name}'");

            if (isLocalPreview)
            {
                var rig = LocalRigReferences.Instance;
                if (rig != null)
                {
                    var ik = current.animator.gameObject.AddComponent<HumanoidAvatarIK>();
                    ik.useLocalRigFloor = true;
                    ik.Init(rig.head, rig.leftHand, rig.rightHand);
                }
                current.SetHeadLayer(MirrorLayer);
            }
            else if (net)
            {
                var ik = current.animator.gameObject.AddComponent<HumanoidAvatarIK>();
                ik.useLocalRigFloor = photonView.IsMine;
                ik.Init(net.head, net.leftHand, net.rightHand);
                if (photonView.IsMine) current.HideHeadFromOwner();
            }
        }
        current.Apply(d);
    }
}