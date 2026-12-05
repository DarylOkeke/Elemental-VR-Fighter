#if PUN_2_OR_NEWER
#warning PUN_2_OR_NEWER is active
#endif

using Photon.Pun;
using Photon.Voice.PUN;
using Photon.Voice.Unity;
using UnityEngine;


/// On the NetworkedPlayer prefab (next to PhotonVoiceView). Makes remote voices 3D so loudness depends on
/// distance between players, and shows a "talking" icon.
/// Prefab: Head child gets  AudioSource + Speaker ; root gets PhotonVoiceView (Use Primary Recorder, Speaker Instance = that Speaker).
public class VoiceSetup : MonoBehaviourPun
{
    [SerializeField] Speaker speaker;
    [SerializeField] float minDistance = 1.5f;
    [SerializeField] float maxDistance = 15f;       // silent beyond this
    [SerializeField] GameObject talkingIcon;

    PhotonVoiceView voiceView;

    void Awake()
    {
        voiceView = GetComponent<PhotonVoiceView>();
        var src = speaker ? speaker.GetComponent<AudioSource>() : null;
        if (src)
        {
            src.spatialBlend = 1f;                  // fully 3D
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = minDistance;
            src.maxDistance = maxDistance;
        }
    }

    void Update()
    {
        if (!talkingIcon || !voiceView) return;
        bool talking = photonView.IsMine
            ? voiceView.IsRecording && voiceView.RecorderInUse != null && voiceView.RecorderInUse.IsCurrentlyTransmitting
            : voiceView.IsSpeaking;
        talkingIcon.SetActive(talking);
    }

    /// Hook to a mute button.
    public void SetMuted(bool muted)
    {
        if (photonView.IsMine && voiceView && voiceView.RecorderInUse != null)
            voiceView.RecorderInUse.TransmitEnabled = !muted;
    }
}
