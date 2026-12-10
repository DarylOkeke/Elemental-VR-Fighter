using Photon.Pun;
using TMPro;
using UnityEngine;

/// <summary>
/// Physical "poke it" button. Shows READY while waiting and REMATCH after the match; hidden otherwise.
/// Also exposes Press() so you can wire it to a UI Button instead.
/// </summary>
public class ReadyButton : MonoBehaviour
{
    public GameObject visual;     // child holding the mesh + label (toggled)
    public Renderer body;
    public TMP_Text label;
    public float pokeRadius = 0.14f;

    static readonly Color Idle = new Color(0.9f, 0.25f, 0.2f);
    static readonly Color On = new Color(0.2f, 0.85f, 0.35f);
    static readonly Color Gold = new Color(0.95f, 0.75f, 0.15f);

    float cooldown;
    bool wasNear;

    void Update()
    {
        MatchManager m = MatchManager.Instance;
        bool active = m != null && PhotonNetwork.InRoom &&
                      (m.State == MatchState.Waiting || m.State == MatchState.MatchOver) &&
                      m.FighterIndex(PhotonNetwork.LocalPlayer) >= 0;
        if (visual != null && visual.activeSelf != active) visual.SetActive(active);
        if (!active) { wasNear = false; return; }

        Color c;
        string text;
        {
            bool over = m.State == MatchState.MatchOver;
            string word = over ? "REMATCH" : "READY";
            bool me = MatchManager.IsReady(PhotonNetwork.LocalPlayer);
            int ready = 0, total = m.Fighters().Count;
            foreach (var p in m.Fighters()) if (MatchManager.IsReady(p)) ready++;
            text = me ? word + "!\n(" + ready + "/" + Mathf.Max(total, m.MinFighters) + ")" : word + "?\ntouch me";
            c = me ? On : (over ? Gold : Idle);
        }
        if (label != null) label.text = text;
        if (body != null) body.material.color = c;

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
        cooldown = Time.time + 0.8f;
        m.ToggleReady(); // Waiting = ready for first fight, MatchOver = ready for rematch
    }
}