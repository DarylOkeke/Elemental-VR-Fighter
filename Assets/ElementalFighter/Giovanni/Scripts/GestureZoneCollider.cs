using UnityEngine;

public class GestureZoneCollider : MonoBehaviour
{
    public string zoneId;
    public string handTag = "PlayerHand";
    public GestureRecognizer recognizer;

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag(handTag))
        {
            return;
        }

        if (recognizer != null)
        {
            recognizer.RegisterZoneHit(zoneId);
        }
    }
}