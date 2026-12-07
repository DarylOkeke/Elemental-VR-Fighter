using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Player height offset (-0.5 .. +0.5 m, 0.05 steps) applied as an extra local Y on the rig's "Camera Offset". It runs
/// after EditorHeadHeightFallback and XROrigin (execution order 200) and re-adds its offset on top of whatever they wrote,
/// so it never fights them. HUD, cards and the world readout register with Follow() and move by the same delta.
/// </summary>
[DefaultExecutionOrder(200)]
public class ComboHeightAdjust : MonoBehaviour
{
    public const float Min = -0.5f, Max = 0.5f, Step = 0.05f;

    private static float current;
    private static readonly List<Transform> followers = new List<Transform>();

    /// <summary>Raised with the new offset in metres.</summary>
    public static event Action<float> Changed;
    public static float Offset { get { return current; } }

    [SerializeField] private string offsetObjectName = "Camera Offset";

    private Transform offsetTransform;
    private float lastWritten = float.NaN;
    private float appliedOffset;

    public static float Snap(float v)
    {
        v = Mathf.Clamp(v, Min, Max);
        v = Mathf.Clamp(Mathf.Round((v - Min) / Step) * Step + Min, Min, Max);
        return Mathf.Round(v * 1000f) / 1000f;   // no float noise (7e-9 instead of 0)
    }

    public static void SetOffset(float value)
    {
        float v = Snap(value);
        if (Mathf.Approximately(v, current)) return;
        float delta = v - current;
        current = v;
        for (int i = followers.Count - 1; i >= 0; i--)
        {
            if (followers[i] == null) { followers.RemoveAt(i); continue; }
            Shift(followers[i], delta);
        }
        Changed?.Invoke(current);
    }

    /// <summary>
    /// Registers a transform (rig child positioned for a 1.6 m head) so it moves with the height offset. The current
    /// offset is applied immediately.
    /// </summary>
    public static void Follow(Transform t)
    {
        if (t == null || followers.Contains(t)) return;
        followers.Add(t);
        if (!Mathf.Approximately(current, 0f)) Shift(t, current);
    }

    private static void Shift(Transform t, float dy)
    {
        var rt = t as RectTransform;
        if (rt != null) rt.anchoredPosition3D += new Vector3(0f, dy, 0f);
        else t.localPosition += new Vector3(0f, dy, 0f);
    }

    private void LateUpdate()
    {
        if (offsetTransform == null)
        {
            GameObject go = GameObject.Find(offsetObjectName);
            if (go == null) return;
            offsetTransform = go.transform;
            lastWritten = float.NaN;
        }
        Vector3 p = offsetTransform.localPosition;
        // if someone else wrote Y since our last write, that value is the new base; otherwise undo our own offset first
        float baseY = float.IsNaN(lastWritten) || !Mathf.Approximately(p.y, lastWritten) ? p.y : lastWritten - appliedOffset;
        float y = baseY + current;
        if (!Mathf.Approximately(p.y, y)) { p.y = y; offsetTransform.localPosition = p; }
        lastWritten = y;
        appliedOffset = current;
    }

    private void OnDisable()
    {
        if (offsetTransform != null && !float.IsNaN(lastWritten))
        {
            Vector3 p = offsetTransform.localPosition;
            p.y -= appliedOffset;
            offsetTransform.localPosition = p;
        }
        lastWritten = float.NaN; appliedOffset = 0f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { current = 0f; followers.Clear(); Changed = null; }
}
