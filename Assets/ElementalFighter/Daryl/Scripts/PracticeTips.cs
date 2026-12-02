using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// first-encounter instructions stay near the object they describe
public sealed class PracticeTips : MonoBehaviour
{
    sealed class Tip
    {
        public Vector3 Location;
        public float Radius;
        public string Message;
        public bool Seen;
    }

    readonly List<Tip> tips = new List<Tip>();
    Transform viewer;
    Transform sign;
    Text text;
    float until;

    public void Initialize(Transform camera)
    {
        viewer = camera;
        var root = new GameObject("Practice first-use sign", typeof(RectTransform), typeof(Canvas));
        sign = root.transform;
        sign.SetParent(transform, false);
        sign.localScale = Vector3.one * .0024f;
        root.GetComponent<RectTransform>().sizeDelta = new Vector2(480, 96);
        root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var label = new GameObject("Tip text", typeof(RectTransform));
        label.transform.SetParent(sign, false);
        text = label.AddComponent<Text>();
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 26;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = new Color(.35f, .96f, .82f);
        text.raycastTarget = false;
        text.gameObject.AddComponent<Outline>().effectColor = Color.black;
        root.SetActive(false);
    }

    public void Add(Vector3 location, float radius, string message)
    {
        tips.Add(new Tip { Location = location, Radius = radius, Message = message });
    }

    public void Tick(bool allowed)
    {
        if (sign == null) return;
        if (!allowed)
        {
            if (sign.gameObject.activeSelf) sign.gameObject.SetActive(false);
            return;
        }

        if (sign.gameObject.activeSelf && Time.time >= until) sign.gameObject.SetActive(false);
        if (!sign.gameObject.activeSelf)
        {
            Tip nearest = null;
            float best = float.MaxValue;
            Vector3 forward = Vector3.ProjectOnPlane(viewer.forward, Vector3.up).normalized;
            foreach (Tip tip in tips)
            {
                Vector3 offset = Vector3.ProjectOnPlane(tip.Location - viewer.position, Vector3.up);
                float distance = offset.magnitude;
                if (!tip.Seen && distance < tip.Radius && distance < best &&
                    Vector3.Dot(forward, offset.normalized) > .40f)
                {
                    nearest = tip;
                    best = distance;
                }
            }

            if (nearest != null)
            {
                nearest.Seen = true;
                sign.position = nearest.Location;
                text.text = nearest.Message;
                sign.gameObject.SetActive(true);
                until = Time.time + 4f;
            }
        }

        if (!sign.gameObject.activeSelf) return;
        Vector3 away = Vector3.ProjectOnPlane(sign.position - viewer.position, Vector3.up);
        if (away.sqrMagnitude > .01f) sign.rotation = Quaternion.LookRotation(away);
    }
}
