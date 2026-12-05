using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

/// Builds the visible avatar from data.
///  - On the NetworkedPlayer prefab: reads the OWNER's Photon player properties, so a change on one client
///    (new avatar prefab, hat, slider...) updates on every client.
///  - With isLocalPreview = true (lobby mirror): reads AvatarProfile.Current, no networking needed.
public class AvatarAppearance : MonoBehaviourPunCallbacks
{
    [SerializeField] AvatarVariant[] variantPrefabs;   // the selectable avatars
    [SerializeField] Transform modelRoot;
    [SerializeField] bool isLocalPreview;

    AvatarVariant current;
    int currentIndex = -1;
    NetworkedAvatar net;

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
        if (isLocalPreview) AvatarProfile.Load();
        Apply();
    }

    void OnProfileChanged() { if (isLocalPreview) Apply(); }

    public override void OnPlayerPropertiesUpdate(Player target, Hashtable changed)
    {
        if (!isLocalPreview && photonView.Owner != null && target == photonView.Owner) Apply();
    }

    void Apply()
    {
        if (variantPrefabs == null || variantPrefabs.Length == 0) return;   // no avatar models registered yet
        AvatarData d = isLocalPreview ? AvatarProfile.Current : AvatarData.FromProps(photonView.Owner?.CustomProperties);
        int idx = Mathf.Clamp(d.avatar, 0, variantPrefabs.Length - 1);

        if (current == null || currentIndex != idx)
        {
            if (current) Destroy(current.gameObject);
            current = Instantiate(variantPrefabs[idx], modelRoot);
            current.transform.localPosition = Vector3.zero;
            current.transform.localRotation = Quaternion.identity;
            currentIndex = idx;

            if (!isLocalPreview && net)
            {
                var ik = current.animator.gameObject.AddComponent<HumanoidAvatarIK>();
                ik.Init(net.head, net.leftHand, net.rightHand);
            }
            if (!isLocalPreview && photonView.IsMine) current.HideHeadFromOwner();
        }
        current.Apply(d);
    }
}
