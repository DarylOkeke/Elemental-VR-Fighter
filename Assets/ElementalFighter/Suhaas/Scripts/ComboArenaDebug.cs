#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>
/// Editor / development-build tools for the arena integration.
/// Keys: F3 or 8 = one fake hit by the local rig, F4 or 9 = meter full (8 and 9 are for keyboards where the F-keys are media keys).
/// Mouse: the same actions as buttons in the top-left of the Game view, with a status text that updates every frame.
/// Each action logs its result to the Console.
/// </summary>
public class ComboArenaDebug : MonoBehaviour
{
    private int next;

    // status
    private readonly StringBuilder sb = new StringBuilder(512);
    private string status = "";
    private string firstKey;          // the first key press ever seen
    private string lastKey = "-";
    private string lastText;          // last character from onTextInput
    private Keyboard subscribedKeyboard;
    private ComboHUD hud;

    // IMGUI resources
    private GUIStyle boxStyle, labelStyle, buttonStyle;
    private Texture2D darkTex;

    private void OnDisable()
    {
        if (subscribedKeyboard != null) subscribedKeyboard.onTextInput -= OnTextInput;
        subscribedKeyboard = null;
    }

    private void OnDestroy()
    {
        if (darkTex != null) Destroy(darkTex);
    }

    private void OnTextInput(char c)
    {
        lastText = c.ToString();
        if (firstKey == null)
        {
            firstKey = "text '" + c + "'";
            Debug.Log("[Suhaas] first keyboard input seen: " + firstKey);
        }
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != subscribedKeyboard)
        {
            if (subscribedKeyboard != null) subscribedKeyboard.onTextInput -= OnTextInput;
            subscribedKeyboard = kb;
            if (kb != null) kb.onTextInput += OnTextInput;
        }

        if (kb != null)
        {
            if (kb.anyKey.wasPressedThisFrame) RememberKey(kb);
            if (kb.f3Key.wasPressedThisFrame || kb.digit8Key.wasPressedThisFrame) FakeHit();
            if (kb.f4Key.wasPressedThisFrame || kb.digit9Key.wasPressedThisFrame) FillMeter();
        }

        status = BuildStatus(kb);
    }

    private void RememberKey(Keyboard kb)
    {
        foreach (KeyControl k in kb.allKeys)
        {
            if (!k.wasPressedThisFrame) continue;
            lastKey = k.displayName + " (" + k.keyCode + ")";
            if (firstKey == null)
            {
                firstKey = lastKey;
                Debug.Log("[Suhaas] first key press seen: " + firstKey);
            }
            return;
        }
        lastKey = "(unknown key)";
    }

    // ---------------------------------------------------------------- actions (shared by keys and buttons)

    private void FakeHit() { FakeHits(1); }

    private void FakeHits(int count)
    {
        ComboTracker tracker = GetComponent<ComboTracker>();
        UltimateMeter meter = GetComponent<UltimateMeter>();
        GameObject attacker = tracker != null ? tracker.Owner : null;
        if (attacker == null)
        {
            Debug.LogWarning("[Suhaas] debug hit: no ComboTracker owner (rig) to attack from.");
            return;
        }
        for (int i = 0; i < count; i++)
        {
            var target = new GameObject("Suhaas_DebugTarget");
            ElementType element = (ElementType)(next++ % 4);
            CombatEvents.RaiseHit(new HitEvent(attacker, target, element, 10f));
            Destroy(target);
            Debug.Log("[Suhaas] debug hit (" + element + ") combo=" + tracker.CurrentCombo +
                      " meter=" + (meter != null ? meter.Normalized.ToString("F2") : "n/a"));
        }
    }

    private void FillMeter()
    {
        ComboTracker tracker = GetComponent<ComboTracker>();
        UltimateMeter meter = GetComponent<UltimateMeter>();
        if (meter == null)
        {
            Debug.LogWarning("[Suhaas] debug meter full: no UltimateMeter on this object.");
            return;
        }
        meter.AddMeter(meter.MaxMeter);
        Debug.Log("[Suhaas] debug meter full combo=" + (tracker != null ? tracker.CurrentCombo.ToString() : "n/a") +
                  " meter=" + meter.Normalized.ToString("F2"));
    }

    // ---------------------------------------------------------------- status text

    private string BuildStatus(Keyboard kb)
    {
        sb.Length = 0;
        sb.Append("Keyboard.current: ").Append(kb == null ? "NULL" : "present").Append('\n');
        sb.Append("Last key: ").Append(lastKey);
        if (lastText != null) sb.Append("   last text: '").Append(lastText).Append('\'');
        sb.Append("   first seen: ").Append(firstKey ?? "none yet").Append('\n');

        ComboTracker tracker = GetComponent<ComboTracker>();
        if (tracker == null) sb.Append("ComboTracker: NOT FOUND on this object\n");
        else
            sb.Append("ComboTracker: owner=").Append(tracker.Owner != null ? tracker.Owner.name : "NULL")
              .Append("  combo=").Append(tracker.CurrentCombo).Append("  max=").Append(tracker.MaxCombo)
              .Append(tracker.isActiveAndEnabled ? "" : "  (DISABLED)").Append('\n');

        UltimateMeter meter = GetComponent<UltimateMeter>();
        sb.Append("Ultimate meter: ").Append(meter != null ? Mathf.FloorToInt(meter.Normalized * 100f) + "%" : "n/a").Append('\n');

        MatchManager mm = MatchManager.Instance;
        sb.Append("MatchManager: ").Append(mm != null ? mm.State.ToString() : "none").Append("   timeScale=").Append(Time.timeScale.ToString("F2"))
          .Append(ComboPause.IsPaused ? "   PAUSED" : "").Append('\n');

        if (hud == null) hud = FindAnyObjectByType<ComboHUD>(FindObjectsInactive.Include);
        if (hud == null)
        {
            sb.Append("ComboHUD: none");
            return sb.ToString();
        }

        Canvas[] canvases = hud.GetComponentsInChildren<Canvas>(true);
        int enabledCount = 0;
        var modes = new StringBuilder();
        foreach (Canvas c in canvases)
        {
            if (c.enabled) enabledCount++;
            if (modes.Length > 0) modes.Append(',');
            modes.Append(c.renderMode);
        }
        sb.Append("ComboHUD: ").Append(hud.isActiveAndEnabled ? "active" : "INACTIVE/disabled")
          .Append("  canvases enabled ").Append(enabledCount).Append('/').Append(canvases.Length)
          .Append("  mode ").Append(modes).Append('\n');

        AppendRow("Score row", hud.CompactScoreText);
        AppendRow("Stats row", hud.CompactStatsText);

        LocalRigReferences rig = LocalRigReferences.Instance;
        if (rig == null || rig.head == null)
        {
            sb.Append("HUD in head space: no LocalRigReferences/head");
        }
        else
        {
            Vector3 v = rig.head.InverseTransformPoint(hud.transform.position);   // x right, y up, z forward
            float dist = v.magnitude;
            float az = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
            float el = Mathf.Atan2(v.y, Mathf.Sqrt(v.x * v.x + v.z * v.z)) * Mathf.Rad2Deg;
            sb.Append("HUD in head space: dist ").Append(dist.ToString("F2")).Append(" m  az ").Append(az.ToString("F0"))
              .Append("  el ").Append(el.ToString("F0")).Append(" deg  (v ").Append(v.x.ToString("F2")).Append(", ")
              .Append(v.y.ToString("F2")).Append(", ").Append(v.z.ToString("F2")).Append(')');
        }
        return sb.ToString();
    }

    // A compact-HUD text row: active state, text, and its rect relative to the panel (top-left origin, y down, pixels).
    private void AppendRow(string label, UnityEngine.UI.Text row)
    {
        sb.Append(label).Append(": ");
        if (row == null) { sb.Append("NONE (not created)\n"); return; }
        RectTransform r = row.rectTransform;
        var panel = hud.transform as RectTransform;
        float panelH = panel != null ? panel.sizeDelta.y : 0f, panelW = panel != null ? panel.sizeDelta.x : 0f;
        float x = r.anchoredPosition.x, y = -r.anchoredPosition.y, w = r.sizeDelta.x, h = r.sizeDelta.y;
        bool inside = x >= 0f && y >= 0f && x + w <= panelW + 0.5f && y + h <= panelH + 0.5f;
        sb.Append(row.gameObject.activeInHierarchy ? "active" : "INACTIVE").Append(row.enabled ? "" : " (component off)")
          .Append("  '").Append(row.text.Replace("\n", " / ")).Append("'  pos (").Append(x.ToString("F0")).Append(", ").Append(y.ToString("F0"))
          .Append(") size (").Append(w.ToString("F0")).Append(" x ").Append(h.ToString("F0")).Append(") panel ").Append(panelW.ToString("F0"))
          .Append(" x ").Append(panelH.ToString("F0")).Append(inside ? " inside" : " OUTSIDE").Append("  font ").Append(row.fontSize)
          .Append("  alpha ").Append(row.color.a.ToString("F2")).Append("  sibling ").Append(r.GetSiblingIndex()).Append('/').Append(hud.transform.childCount - 1).Append('\n');
    }

    // ---------------------------------------------------------------- IMGUI

    private void EnsureStyles()
    {
        if (boxStyle != null) return;
        darkTex = new Texture2D(1, 1);
        darkTex.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.85f));
        darkTex.Apply();
        boxStyle = new GUIStyle(GUI.skin.box) { padding = new RectOffset(10, 10, 8, 8) };
        boxStyle.normal.background = darkTex;
        labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = false, richText = false };
        labelStyle.normal.textColor = Color.white;
        buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 18 };
    }

    private void OnGUI()
    {
        EnsureStyles();
        const float pad = 10f, w = 760f, btnH = 40f;
        float textH = labelStyle.CalcHeight(new GUIContent(status), w) + 4f;
        var area = new Rect(pad, pad, w + 20f, btnH + textH + 40f);
        GUI.Box(area, GUIContent.none, boxStyle);

        float x = area.x + 10f, y = area.y + 8f, bw = (w - 20f) / 3f;
        if (GUI.Button(new Rect(x, y, bw, btnH), "Fake hit", buttonStyle)) FakeHit();
        if (GUI.Button(new Rect(x + bw + 10f, y, bw, btnH), "Fake hit x3", buttonStyle)) FakeHits(3);
        if (GUI.Button(new Rect(x + 2f * (bw + 10f), y, bw, btnH), "Meter full", buttonStyle)) FillMeter();
        GUI.Label(new Rect(x, y + btnH + 8f, w, textH + 20f), status, labelStyle);
    }
}
#endif
