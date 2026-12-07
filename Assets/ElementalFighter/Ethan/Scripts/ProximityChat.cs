using System.Collections;
using Photon.Pun;
using TMPro;
using UnityEngine;

/// Text chat bubbles that are only visible to players within hearingRange of the speaker, fading with distance.
/// Call Send("...") from UI buttons (quick-chat phrases) or a virtual keyboard.
/// Prefab: a world-space Canvas above the head with a CanvasGroup + TMP_Text (assign both).
[RequireComponent(typeof(NetworkedAvatar))]
public class ProximityChat : MonoBehaviourPun
{
    [SerializeField] float hearingRange = 10f;
    [SerializeField] float bubbleSeconds = 5f;
    [SerializeField] TMP_Text bubbleText;
    [SerializeField] CanvasGroup bubbleGroup;
    [SerializeField] Vector3 bubbleOffset = new Vector3(0, 0.35f, 0);

    NetworkedAvatar avatar;
    Coroutine hideRoutine;

    void Awake() { avatar = GetComponent<NetworkedAvatar>(); if (bubbleGroup) bubbleGroup.alpha = 0; }

    public void Send(string message)
    {
        if (!photonView.IsMine || string.IsNullOrWhiteSpace(message)) return;
        photonView.RPC(nameof(RPC_Chat), RpcTarget.All, message);
    }

    [PunRPC]
    void RPC_Chat(string message)
    {
        var listener = LocalRigReferences.Instance;
        float dist = listener ? Vector3.Distance(listener.head.position, avatar.head.position) : 0f;
        if (!photonView.IsMine && dist > hearingRange) return;      // out of earshot: nothing shown

        bubbleText.text = message;
        bubbleGroup.alpha = photonView.IsMine ? 1f : Mathf.Clamp01(1.2f - dist / hearingRange);
        if (hideRoutine != null) StopCoroutine(hideRoutine);
        hideRoutine = StartCoroutine(Hide());
    }

    IEnumerator Hide() { yield return new WaitForSeconds(bubbleSeconds); bubbleGroup.alpha = 0; }

    void LateUpdate()
    {
        if (bubbleGroup.alpha <= 0f) return;
        var t = bubbleGroup.transform;
        t.position = avatar.head.position + bubbleOffset;
        var listener = LocalRigReferences.Instance;
        if (listener) t.rotation = Quaternion.LookRotation(t.position - listener.head.position);   // billboard
    }
}
