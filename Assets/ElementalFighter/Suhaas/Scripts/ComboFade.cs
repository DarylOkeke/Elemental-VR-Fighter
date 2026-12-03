using System;
using System.Collections;
using UnityEngine;

/// <summary>Black fade for level changes: a quad in front of the main camera (works in a headset, unlike an overlay canvas).</summary>
public class ComboFade : MonoBehaviour
{
    private Material material;

    /// <summary>Fades the view to black, then calls onDone. Without a main camera onDone runs at once.</summary>
    public static void FadeOut(float seconds, Action onDone)
    {
        ComboFade f = Create(0f);
        if (f == null) { if (onDone != null) onDone(); return; }
        f.StartCoroutine(f.Run(0f, 1f, seconds, onDone));
    }

    /// <summary>Starts black and fades in.</summary>
    public static void FadeIn(float seconds)
    {
        ComboFade f = Create(1f);
        if (f != null) f.StartCoroutine(f.Run(1f, 0f, seconds, null));
    }

    private static ComboFade Create(float startAlpha)
    {
        Camera cam = Camera.main;
        if (cam == null) return null;
        foreach (ComboFade old in FindObjectsByType<ComboFade>()) Destroy(old.gameObject);
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "ComboFade";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(cam.transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, Mathf.Max(0.4f, cam.nearClipPlane + 0.1f));
        go.transform.localScale = new Vector3(4f, 4f, 1f);
        Shader sh = Shader.Find("UI/Default");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        var f = go.AddComponent<ComboFade>();
        f.material = new Material(sh);
        f.material.SetFloat("unity_GUIZTestMode", 8f);   // always on top
        f.material.renderQueue = 4000;
        f.SetAlpha(startAlpha);
        go.GetComponent<MeshRenderer>().sharedMaterial = f.material;
        return f;
    }

    private void SetAlpha(float a)
    {
        material.color = new Color(0f, 0f, 0f, a);
        GetComponent<MeshRenderer>().enabled = a > 0.001f;
    }

    private IEnumerator Run(float from, float to, float seconds, Action onDone)
    {
        float t = 0f;
        while (t < seconds)
        {
            t += Time.unscaledDeltaTime;
            SetAlpha(Mathf.Lerp(from, to, Mathf.Clamp01(t / seconds)));
            yield return null;
        }
        SetAlpha(to);
        if (onDone != null) onDone();
        if (to <= 0f) Destroy(gameObject);
    }

    private void OnDestroy() { if (material != null) Destroy(material); }
}
