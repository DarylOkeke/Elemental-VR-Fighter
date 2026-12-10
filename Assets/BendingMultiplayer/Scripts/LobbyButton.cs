using Photon.Pun;
using TMPro;
using UnityEngine;

/// <summary>Poke button that appears after the match ends and sends you back to the lobby scene.</summary>
public class LobbyButton : MonoBehaviour
{
    public GameObject visual;
    public Renderer body;
    public TMP_Text label;
    public float pokeRadius = 0.14f;

    float cooldown;
    bool wasNear;

    void Update()
    {
        MatchManager m = MatchManager.Instance;
        bool active = m != null && PhotonNetwork.InRoom && m.State == MatchState.MatchOver;
        if (visual != null && visual.activeSelf != active) visual.SetActive(active);
        if (!active) { wasNear = false; return; }

        if (label != null) label.text = "BACK TO\nLOBBY";
        if (body != null) body.material.color = new Color(0.25f, 0.5f, 0.95f);

        LocalRigReferences rig = LocalRigReferences.Instance;
        if (rig == null) return;
        bool near = Near(rig.leftHand) || Near(rig.rightHand);
        if (near && !wasNear && Time.time >= cooldown) Press();
        wasNear = near;
    }

    bool Near(Transform hand)
    {
        return hand != null && Vector3.Distance(hand.position, transform.position) < pokeRadius;
    }

    public void Press()
    {
        MatchManager m = MatchManager.Instance;
        if (m == null) return;
        cooldown = Time.time + 1f;
        m.LeaveToLobby();
    }
}
