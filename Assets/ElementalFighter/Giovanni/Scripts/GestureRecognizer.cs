using System;
using System.Collections.Generic;
using UnityEngine;

public class GestureRecognizer : MonoBehaviour
{
    public event Action<GestureType> OnGestureRecognized;

    public float sequenceTimeout = 1.25f;
    private List<string> recentZones = new List<string>();
    private float lastHitTime;

    public void RegisterZoneHit(string zoneId)
    {
        if (Time.time - lastHitTime > sequenceTimeout)
        {
            recentZones.Clear();
        }

        lastHitTime = Time.time;

        // Avoid duplicate consecutive triggers from the same zone
        if (recentZones.Count > 0 && recentZones[recentZones.Count - 1] == zoneId)
        {
            return;
        }

        recentZones.Add(zoneId);
        EvaluateSequence();
    }

    private void EvaluateSequence()
    {
        if (MatchesSequence("Chest", "Forward"))
        {
            TriggerGesture(GestureType.Attack);
            return;
        }

        if (MatchesSequence("Low", "Chest"))
        {
            TriggerGesture(GestureType.Shield);
            return;
        }

        if (MatchesSequence("Low", "Chest", "Up"))
        {
            TriggerGesture(GestureType.Ultimate);
            return;
        }
    }

    private bool MatchesSequence(params string[] targetSequence)
    {
        if (recentZones.Count < targetSequence.Length)
        {
            return false;
        }

        int startIndex = recentZones.Count - targetSequence.Length;
        for (int i = 0; i < targetSequence.Length; i++)
        {
            if (recentZones[startIndex + i] != targetSequence[i])
            {
                return false;
            }
        }

        return true;
    }

    private void TriggerGesture(GestureType gesture)
    {
        recentZones.Clear();
        Debug.Log($"[GestureRecognizer] Recognized gesture: {gesture}");

        if (OnGestureRecognized != null)
        {
            OnGestureRecognized.Invoke(gesture);
        }
    }
}