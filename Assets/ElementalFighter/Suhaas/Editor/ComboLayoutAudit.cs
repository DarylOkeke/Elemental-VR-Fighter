using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Headset-comfort layout audit (edit mode, no simulator). A standing head at (0, 1.6, 0) in the Daryl rig's local space
/// looks along +Z. Every element is reduced to four corners and measured in distance, azimuth and elevation, then checked
/// against the comfort rules. Menu: Tools > Suhaas > Audit headset layout. Scene gizmo: Tools > Suhaas > Layout audit gizmo.
/// </summary>
public static class ComboLayoutAudit
{
    public static readonly Vector3 Head = new Vector3(0f, 1.6f, 0f);

    public enum Kind { Panel, Target }

    public class Element
    {
        public string Name;
        public Kind Kind;
        public Vector3[] Corners = new Vector3[4];     // rig-local, order: bottom-left, bottom-right, top-right, top-left
        public Vector3 Center;
        public bool MustRead;        // distance rule 1-3 m
        public bool IsHud;           // 35 deg horizontal, -25..+15 vertical
        public bool Central;         // centre within 15 deg of straight ahead
        public bool FollowsHand;     // controller labels: tied to the hands by design (not compared with other elements)
        public bool Modal;           // pause menu: owns the centre while open, the game is paused (not compared with other elements)
        public bool IgnoreLures;     // the door: lures are transient, one at a time and hover 2+ m in front of it (not compared)
        public string Group = "";    // elements of one group are never visible together (reveal card / sandbox banner, the lures, one chart)
        public string Note = "";
        // measured
        public float Dist, MinCornerDist, Az, El, AzMin, AzMax, ElMin, ElMax;
        public float Overlap; public string OverlapWith = "";
        public string Verdict; public string Checks;
    }

    // ---------------------------------------------------------------- gathering

    private static Element MakePanel(string name, Vector3 center, Quaternion rot, float w, float h)
    {
        var e = new Element { Name = name, Kind = Kind.Panel, Center = center };
        e.Corners[0] = center + rot * new Vector3(-w / 2f, -h / 2f, 0f);
        e.Corners[1] = center + rot * new Vector3(w / 2f, -h / 2f, 0f);
        e.Corners[2] = center + rot * new Vector3(w / 2f, h / 2f, 0f);
        e.Corners[3] = center + rot * new Vector3(-w / 2f, h / 2f, 0f);
        return e;
    }

    // ---------------------------------------------------------------- text size (part 9)

    /// <summary>Pixels added to a Flow card at the current text size, measured in Play mode (see Docs/summary.md, "Accessibility").</summary>
    private static float FlowExtra(string card)
    {
        float s = ComboTheme.Scale;
        if (s <= 1.001f) return 0f;
        int i = s > 1.4f ? 1 : 0;
        switch (card)
        {
            case "reveal": return new[] { 150f, 250f }[i];
            case "sandbox": return new[] { 90f, 150f }[i];
            case "level": return new[] { 150f, 260f }[i];
            case "achToast": return new[] { 40f, 90f }[i];
            case "hlToast": return new[] { 40f, 90f }[i];
            default: return 0f;
        }
    }

    /// <summary>A panel whose canvas is zoomed with the text size and kept inside the comfort cone (ComboCard Zoom).</summary>
    private static Element ZoomPanel(string name, Vector3 pos, Vector2 pixels, float scale, bool fit, float maxZoom = 99f, float bottomDeg = -24f)
    {
        float z = Mathf.Min(ComboTheme.Scale, maxZoom);
        float w = pixels.x * scale * z, h = pixels.y * scale * z;
        if (fit) pos.y = ComboTheme.FitY(pos.y, pos.z, h, 14.5f, bottomDeg);
        return MakePanel(name, pos, Quaternion.identity, w, h);
    }

    /// <summary>A panel whose width stays and whose height grows upwards with the text (ComboCard Flow).</summary>
    private static Element FlowPanel(string name, Vector3 pos, Vector2 pixels, float scale, string card)
    {
        float extra = FlowExtra(card);
        float h = (pixels.y + extra) * scale;
        float y = pos.y + extra * scale * 0.5f;
        y = Mathf.Min(y, Mathf.Max(pos.y, Head.y + pos.z * Mathf.Tan(14f * Mathf.Deg2Rad)));
        return MakePanel(name, new Vector3(pos.x, y, pos.z), Quaternion.identity, pixels.x * scale, h);
    }

    private static void ScaleAbout(Element e, Vector3 pivot, float k)
    {
        for (int i = 0; i < 4; i++) e.Corners[i] = pivot + (e.Corners[i] - pivot) * k;
        e.Center = pivot + (e.Center - pivot) * k;
    }

    private static Element MakeDisc(string name, Vector3 center, float radius)
    {
        // a square of side 2r facing the head
        Vector3 dir = (center - Head).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
        right.Normalize();
        Vector3 up = Vector3.Cross(dir, right);
        var e = new Element { Name = name, Kind = Kind.Target, Center = center };
        e.Corners[0] = center + (-right - up) * radius;
        e.Corners[1] = center + (right - up) * radius;
        e.Corners[2] = center + (right + up) * radius;
        e.Corners[3] = center + (-right + up) * radius;
        return e;
    }

    private static Element FromRect(string name, RectTransform rt, Transform rig)
    {
        var w = new Vector3[4];
        rt.GetWorldCorners(w);
        var e = new Element { Name = name, Kind = Kind.Panel };
        Vector3 sum = Vector3.zero;
        for (int i = 0; i < 4; i++) { e.Corners[i] = rig.InverseTransformPoint(w[i]); sum += e.Corners[i]; }
        e.Center = sum / 4f;
        return e;
    }

    // a w x h rectangle centred at a door-local point, facing the same way as the door's front
    private static Element FromWorld(string name, Transform rig, Transform t, Vector3 localCentre, float w, float h)
    {
        var e = new Element { Name = name, Kind = Kind.Panel };
        Vector3[] c =
        {
            new Vector3(-w / 2f, -h / 2f, 0f), new Vector3(w / 2f, -h / 2f, 0f), new Vector3(w / 2f, h / 2f, 0f), new Vector3(-w / 2f, h / 2f, 0f)
        };
        Vector3 sum = Vector3.zero;
        for (int i = 0; i < 4; i++) { e.Corners[i] = rig.InverseTransformPoint(t.TransformPoint(localCentre + c[i])); sum += e.Corners[i]; }
        e.Center = sum / 4f;
        return e;
    }

    public static List<Element> Collect()
    {
        var list = new List<Element>();
        GameObject rigGo = GameObject.Find("Daryl_MovementRig");
        if (rigGo == null) { Debug.LogError("Layout audit: Daryl_MovementRig not found (open ComboTest)."); return list; }
        Transform rig = rigGo.transform;

        ComboHUD hud = Object.FindAnyObjectByType<ComboHUD>();
        if (hud != null)
        {
            Element e = FromRect("Combo HUD panel", (RectTransform)hud.transform, rig);
            // the text layout grows the panel (ComboHUD.ComputeLayout): half of the growth goes up, half down (centre pivot)
            bool levelScene = Object.FindAnyObjectByType<ComboLevelController>() != null;
            float growth = ComboHUD.PanelHeightFor(levelScene) - ((RectTransform)hud.transform).rect.height;
            if (growth > 0.5f)
            {
                Vector3 upL = rig.InverseTransformDirection(hud.transform.up).normalized;
                float m = growth * 0.5f * hud.transform.lossyScale.y / Mathf.Max(0.0001f, rig.lossyScale.y);
                e.Corners[0] -= upL * m; e.Corners[3] -= upL * m; e.Corners[1] += upL * m; e.Corners[2] += upL * m;
            }
            e.MustRead = true; e.IsHud = true;
            ScaleAbout(e, rig.InverseTransformPoint(hud.transform.position), Mathf.Min(ComboTheme.Scale, ComboHUD.HudMaxZoom));
            list.Add(e);
            var so = new SerializedObject(hud);
            Vector3 sandboxPos = so.FindProperty("sandboxCardLocalPosition").vector3Value;
            Element sb = FlowPanel("Sandbox banner", sandboxPos, new Vector2(1000f, 340f), 0.001f, "sandbox");
            sb.MustRead = true; sb.Central = true; sb.Group = "stage"; sb.Note = "1.0 x 0.34 m, scale set in code; never shown with the reveal card";
            list.Add(sb);
        }

        foreach (Transform t in Resources.FindObjectsOfTypeAll<Transform>())
        {
            if (t.name != "LockedHintStrip" || !t.gameObject.scene.IsValid()) continue;
            Element e = FromRect("Locked hint strip", (RectTransform)t, rig);
            ScaleAbout(e, e.Center, ComboTheme.Scale);
            for (int k = 0; k < 4; k++) e.Corners[k] += Vector3.up * ComboHUD.StripLift;
            e.Center += Vector3.up * ComboHUD.StripLift;
            if (ComboTheme.Scale > 1.001f) e.Group = "stage";   // waits while a stage card is showing
            e.MustRead = true; e.Central = true;
            list.Add(e);
            break;
        }

        ComboProgression prog = Object.FindAnyObjectByType<ComboProgression>();
        if (prog != null)
        {
            Vector3 p = new SerializedObject(prog).FindProperty("revealLocalPosition").vector3Value;
            Element e = FlowPanel("Reveal card", p, new Vector2(1100f, 420f), 0.001f, "reveal");
            e.MustRead = true; e.Central = true; e.Group = "stage"; e.Note = "1.1 x 0.42 m, scale set in code; never shown with the sandbox banner";
            list.Add(e);
        }

        ComboPauseMenu menu = Object.FindAnyObjectByType<ComboPauseMenu>();
        if (menu != null)
        {
            var so = new SerializedObject(menu);
            float d = so.FindProperty("distanceFromHead").floatValue;
            float yOff = so.FindProperty("verticalOffset").floatValue;
            Vector2 size = ComboPauseMenu.PanelPixels;
            float s = ComboPauseMenu.PanelScale * ComboTheme.Scale;
            float pd, py;
            ComboPauseMenu.Placement(d, yOff, out pd, out py);
            Element e = MakePanel("Pause menu (as placed)", Head + new Vector3(0f, py, pd), Quaternion.identity, size.x * s, size.y * s);
            e.MustRead = true; e.Central = true; e.Modal = true; e.Note = "modal: game paused while open; bottom edge must stay above -8 deg (Health HUD bar)";
            list.Add(e);
        }

        ComboTrainer trainer = Object.FindAnyObjectByType<ComboTrainer>();
        if (trainer != null)
        {
            // Show Resources / F1: always the world-space panel, placed from the head pose (1.7 m ahead, 0.05 m below the eyes)
            Element e = MakePanel("Resources panel (F1 / Show Resources, modal)", Head + new Vector3(0f, -ComboResourcesPanel.CenterBelowHead, ComboResourcesPanel.Distance), Quaternion.identity,
                                  ComboResourcesPanel.CardPixels.x * ComboResourcesPanel.CardScale, ComboResourcesPanel.CardPixels.y * ComboResourcesPanel.CardScale);
            e.MustRead = true; e.IsHud = true; e.Central = true; e.Modal = true; e.Note = "1.5 x 0.9 m at 1.7 m, replaces the pause menu while open, fonts grow inside it";
            list.Add(e);
        }

        // level scenes: intro / "LEVEL COMPLETE" banner (same place as the reveal card) and the door
        ComboLevelController level = Object.FindAnyObjectByType<ComboLevelController>();
        if (level != null)
        {
            Element e = FlowPanel("Level intro / complete banner", ComboLevelController.CardLocalPosition, ComboLevelController.CardPixels, ComboLevelController.CardScale, "level");
            e.MustRead = true; e.Central = true; e.Group = "stage"; e.Note = "1.1 x 0.47 m, shown only while no reveal / sandbox is";
            list.Add(e);
        }
        {
            // score screen (created at runtime): modal like the pause menu, must stay inside the 35 degree comfort cone
            Element e = ZoomPanel("Score card (modal)", ComboScoreScreen.LocalPosition, ComboScoreScreen.CardPixels, ComboScoreScreen.CardScale, true);
            e.MustRead = true; e.IsHud = true; e.Central = true; e.Modal = true; e.Note = "1.2 x 0.75 m, modal: nothing else is shown behind it";
            list.Add(e);
        }
        {
            // part 7A: unlock / highlight toasts (one at a time; they wait while a stage card, the score card or a menu is up) and the
            // achievements / highlights viewer (modal, same place as the score card)
            Element t1 = FlowPanel("Achievement toast", ComboToasts.AchievementPosition, ComboToasts.AchievementPixels, ComboToasts.Scale, "achToast");
            t1.MustRead = true; t1.Central = true; t1.Group = "stage"; t1.Note = "0.7 x 0.14 m, 3 s, waits while a stage card / score card / menu is open";
            list.Add(t1);
            Element t2 = FlowPanel("Highlight toast", ComboToasts.HighlightPosition, ComboToasts.HighlightPixels, ComboToasts.Scale, "hlToast");
            t2.MustRead = true; t2.Central = true; t2.Group = "stage"; t2.Note = "0.66 x 0.14 m, never together with the achievement toast";
            list.Add(t2);
            Element pn = ZoomPanel("Achievements / Highlights panel (modal)", ComboCollectionsPanel.LocalPosition, ComboCollectionsPanel.CardPixels, ComboCollectionsPanel.CardScale, true);
            pn.MustRead = true; pn.IsHud = true; pn.Central = true; pn.Modal = true; pn.Note = "1.2 x 0.75 m, opened from the pause menu (game paused)";
            list.Add(pn);
            Element ap = ZoomPanel("Accessibility panel (modal)", ComboAccessibilityPanel.LocalPosition, ComboAccessibilityPanel.CardPixels, ComboAccessibilityPanel.CardScale, true, ComboAccessibilityPanel.MaxZoom);
            ap.MustRead = true; ap.IsHud = true; ap.Central = true; ap.Modal = true; ap.Note = "1.2 x 0.64 m at 1.6 m, opened from the pause menu (game paused)";
            list.Add(ap);
        }
        {
            // part 7B: the "Welcome back" start card (modal, once per session) and the small "Saved" tag in the HUD corner
            Element sc = ZoomPanel("Start card (modal)", ComboStartCard.LocalPosition, ComboStartCard.CardPixels, ComboStartCard.CardScale, true);
            sc.MustRead = true; sc.IsHud = true; sc.Central = true; sc.Modal = true; sc.Note = "1.0 x 0.54 m, once per session, game held while open";
            list.Add(sc);
            Element st = ZoomPanel("Saved tag", ComboSavedTag.LocalPosition, ComboSavedTag.Pixels, ComboSavedTag.Scale, true, 99f, ComboSavedTag.BottomLimit);
            st.MustRead = true; st.IsHud = true; st.Note = "0.3 x 0.07 m, 1.5 s, low centre below the health HUD, blocks nothing";
            list.Add(st);
        }
        ComboDoor door = Object.FindAnyObjectByType<ComboDoor>();
        if (door != null)
        {
            Transform dt = door.transform;
            Element e = FromWorld("Door (frame + sign)", rig, dt, new Vector3(0f, 1.35f, -0.19f), 1.4f, 2.7f + 0.4f * (ComboTheme.Scale - 1f));
            e.Note = "1.4 x 2.7 m; lure slots not compared (transient, 2+ m in front)"; e.IgnoreLures = true;
            list.Add(e);
            Element h = FromWorld("Door hint (hover)", rig, dt, new Vector3(0f, 2.95f + ComboDoor.HintLift, -0.19f), ComboDoor.HintBox.x, ComboDoor.HintBox.y);
            h.Note = "text above the open door, only while hovered"; h.IgnoreLures = true;
            list.Add(h);
        }

        // controller hint labels at the simulator's rest pose: hand (+-0.1, head-0.05, 0.3), label 0.11 m to the side
        foreach (float side in new[] { -1f, 1f })
        {
            Element e = MakePanel(side < 0 ? "Controller hint (left)" : "Controller hint (right)", Head + new Vector3(0.1f * side + 0.11f * side, 0f, 0.3f), Quaternion.identity, 0.28f, 0.14f);
            e.FollowsHand = true; e.Note = "follows the hand by design";
            list.Add(e);
        }

        GameObject health = null;
        foreach (Transform t in Resources.FindObjectsOfTypeAll<Transform>()) if (t.name == "Health HUD" && t.gameObject.scene.IsValid()) { health = t.gameObject; break; }
        if (health != null)
        {
            Element e = FromRect("Health HUD (Daryl)", (RectTransform)health.transform, rig);
            e.MustRead = true; e.IsHud = true; e.Note = "Daryl's file, not changed";
            list.Add(e);
        }

        GameObject dummy = GameObject.Find("Enemy_DummyTarget");
        if (dummy != null) { Element e = MakeDisc("Dummy target", rig.InverseTransformPoint(dummy.transform.position), 0.5f); list.Add(e); }
        if (dummy != null)
        {
            // part 8: the expressive face on its head plate above the dummy (yaw-only billboard towards the player)
            Element fe = MakePanel("Dummy face", rig.InverseTransformPoint(dummy.transform.position + ComboFaceSpawner.FaceOffset), Quaternion.identity,
                                   ComboFace.PlateWidth + 0.1f, ComboFace.PlateHeight + 0.1f);
            fe.Group = "stage"; fe.Note = "steps aside while a stage card is up; head plate 1.5 x 1.0 m above the dummy cube, at the dummy's distance; angular width = az range";
            list.Add(fe);
        }

        ComboSequenceRunner runner = Object.FindAnyObjectByType<ComboSequenceRunner>();
        if (runner != null)
        {
            SerializedProperty charts = new SerializedObject(runner).FindProperty("charts");
            for (int c = 0; c < charts.arraySize; c++)
            {
                var asset = charts.GetArrayElementAtIndex(c).objectReferenceValue as TextAsset;
                if (asset == null) continue;
                ChartData data = JsonUtility.FromJson<ChartData>(asset.text);
                if (data == null || data.targets == null) continue;
                foreach (ChartTarget ct in data.targets)
                    if (ct.position != null && ct.position.Length >= 3)
                    {
                        Element te = MakeDisc(data.name + ": " + ct.label, new Vector3(ct.position[0], ct.position[1], ct.position[2]), 0.2f);
                        te.Group = "chart:" + data.name;
                        list.Add(te);
                    }
            }
        }

        ComboLureSpawner spawner = Object.FindAnyObjectByType<ComboLureSpawner>();
        if (spawner != null)
        {
            SerializedProperty slots = new SerializedObject(spawner).FindProperty("slots");
            for (int i = 0; i < slots.arraySize; i++)
            {
                Element le = MakeDisc("Lure slot " + i, slots.GetArrayElementAtIndex(i).vector3Value, 0.225f);
                le.Group = "lure";
                list.Add(le);
            }
        }
        return list;
    }

    // ---------------------------------------------------------------- measuring

    private static Vector2 AzEl(Vector3 p)
    {
        Vector3 d = p - Head;
        return new Vector2(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg);
    }

    private static Rect Box(Element e) { return Rect.MinMaxRect(e.AzMin, e.ElMin, e.AzMax, e.ElMax); }

    private static float OverlapArea(Rect a, Rect b)
    {
        float w = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
        float h = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
        return w > 0f && h > 0f ? w * h : 0f;
    }

    private static void Measure(Element e)
    {
        e.AzMin = e.ElMin = 999f; e.AzMax = e.ElMax = -999f; e.MinCornerDist = 999f;
        foreach (Vector3 c in e.Corners)
        {
            Vector2 a = AzEl(c);
            e.AzMin = Mathf.Min(e.AzMin, a.x); e.AzMax = Mathf.Max(e.AzMax, a.x);
            e.ElMin = Mathf.Min(e.ElMin, a.y); e.ElMax = Mathf.Max(e.ElMax, a.y);
            e.MinCornerDist = Mathf.Min(e.MinCornerDist, Vector3.Distance(Head, c));
        }
        Vector2 ce = AzEl(e.Center);
        e.Az = ce.x; e.El = ce.y;
        e.Dist = Vector3.Distance(Head, e.Center);
    }

    /// <summary>Measures and checks every element; returns the number of WARNs.</summary>
    public static int Run(List<Element> list)
    {
        foreach (Element e in list) Measure(e);

        // hands rest zone: 0.3 m in front, 0.3 m below eye, about 0.6 x 0.3 m
        Element zone = MakePanel("Hands rest zone", Head + new Vector3(0f, -0.3f, 0.3f), Quaternion.identity, 0.6f, 0.3f);
        Measure(zone);
        Rect zoneBox = Box(zone);

        int warns = 0;
        foreach (Element e in list)
        {
            var checks = new StringBuilder();
            bool warn = false;

            // D: distance 1-3 m for what must be read; N: not closer than 0.6 m
            if (e.MustRead && !e.FollowsHand) { bool ok = e.Dist >= 1f && e.Dist <= 3f; checks.Append(ok ? "D:ok " : "D:WARN "); warn |= !ok; }
            if (!e.FollowsHand && e.Kind == Kind.Panel) { bool ok = e.MinCornerDist >= 0.6f; checks.Append(ok ? "N:ok " : "N:WARN "); warn |= !ok; }

            // V: HUD / readouts inside 35 deg and -25..+15
            if (e.IsHud)
            {
                bool ok = e.AzMin >= -35f && e.AzMax <= 35f && e.ElMin >= -25f && e.ElMax <= 15f;
                checks.Append(ok ? "V:ok " : "V:WARN ");
                warn |= !ok;
            }
            // C: central elements within 15 deg of straight ahead (centre)
            if (e.Central)
            {
                bool ok = Mathf.Abs(e.Az) <= 15f && Mathf.Abs(e.El) <= 15f;
                checks.Append(ok ? "C:ok " : "C:WARN ");
                warn |= !ok;
            }

            // O: angular overlap with other panels / targets (percent of the smaller box); H: hands rest zone
            e.Overlap = 0f; e.OverlapWith = "";
            bool hidden = false; string hiddenBy = "";
            Rect b = Box(e);
            float areaE = Mathf.Max(b.width * b.height, 1e-4f);
            foreach (Element o in list)
            {
                if (o == e) continue;
                if (e.Kind == Kind.Target && o.Kind == Kind.Target) continue;        // targets never compete with each other
                if (e.FollowsHand || o.FollowsHand || e.Modal || o.Modal) continue;            // by design, see Note
                if ((e.IgnoreLures && o.Group == "lure") || (o.IgnoreLures && e.Group == "lure")) continue;
                if (e.Group.Length > 0 && e.Group == o.Group) continue;                      // never visible together
                Rect ob = Box(o);
                float inter = OverlapArea(b, ob);
                if (inter <= 0f) continue;
                float pct = 100f * inter / Mathf.Min(areaE, Mathf.Max(ob.width * ob.height, 1e-4f));
                if (pct > e.Overlap) { e.Overlap = pct; e.OverlapWith = o.Name; }
                if (e.Kind == Kind.Panel && o.Kind == Kind.Panel && o.Dist < e.Dist && 100f * inter / areaE >= 98f) { hidden = true; hiddenBy = o.Name; }
            }
            bool overlapOk = e.Overlap < 1f;
            checks.Append(overlapOk ? "O:ok " : "O:WARN(" + e.Overlap.ToString("0") + "% " + e.OverlapWith + ") ");
            warn |= !overlapOk;
            if (hidden) { checks.Append("N:hidden behind " + hiddenBy + " "); warn = true; }

            if (!e.FollowsHand && OverlapArea(b, zoneBox) > 0f && e.Kind == Kind.Panel) { checks.Append("H:WARN "); warn = true; }

            e.Checks = checks.ToString().Trim();
            e.Verdict = warn ? "WARN" : "PASS";
            if (e.FollowsHand || e.Modal) e.Verdict = warn ? "WARN" : "PASS*";
            if (warn) warns++;
        }
        return warns;
    }

    public static string Table(List<Element> list, string title)
    {
        var sb = new StringBuilder();
        sb.AppendLine(title);
        sb.AppendLine("Head (0,1.6,0) rig-local, looking +Z. az/el in degrees (centre), corner extents, angular size (w x h).");
        sb.AppendLine("Element | dist m | centre az/el | az range | el range | size | verdict | checks");
        foreach (Element e in list)
        {
            sb.Append(e.Name).Append(" | ").Append(e.Dist.ToString("0.00")).Append(" | ")
              .Append(e.Az.ToString("0")).Append("/").Append(e.El.ToString("0")).Append(" | ")
              .Append(e.AzMin.ToString("0")).Append("..").Append(e.AzMax.ToString("0")).Append(" | ")
              .Append(e.ElMin.ToString("0")).Append("..").Append(e.ElMax.ToString("0")).Append(" | ")
              .Append((e.AzMax - e.AzMin).ToString("0")).Append("x").Append((e.ElMax - e.ElMin).ToString("0")).Append(" | ")
              .Append(e.Verdict).Append(" | ").Append(e.Checks);
            if (e.Note.Length > 0) sb.Append("  [").Append(e.Note).Append("]");
            sb.AppendLine();
        }
        return sb.ToString();
    }


    // ---------------------------------------------------------------- text rect overlap (Combo HUD)

    private static bool Under(Transform t, Transform root, string name)
    {
        for (; t != null && t != root; t = t.parent) if (t.name == name) return true;
        return false;
    }

    private static bool Overlaps(Rect a, Rect b)
    {
        return Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin) > 0.5f && Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin) > 0.5f;
    }

    /// <summary>
    /// Reports every pair of text rects on the combo / mastery HUD that overlap at the current text size, texts below 28 px and rows
    /// that leave the panel. The rows laid out by code (ComboHUD.ComputeLayout) are taken from that table, the others from the prefab
    /// shifted by the band growth. Popups that are never shown together (judgement / MISS) and the never-shown sandbox banner are skipped.
    /// Does not depend on the strings, so Simplified text gives the same result. Returns the WARN count.
    /// </summary>
    public static int CheckHudTextRects(StringBuilder report)
    {
        ComboHUD hud = Object.FindAnyObjectByType<ComboHUD>();
        if (hud == null) return 0;
        bool level = Object.FindAnyObjectByType<ComboLevelController>() != null;
        float f = ComboHUD.FontFactorFor(ComboTheme.Scale);
        ComboHUD.HudLayout lay = ComboHUD.ComputeLayout(f, level);
        var rt = (RectTransform)hud.transform;
        float shift = Mathf.Abs(rt.rect.height - lay.height) < 0.5f ? 0f : lay.dy;   // already laid out (play mode) or still the prefab
        var names = new List<string>(); var rects = new List<Rect>();
        var managed = new HashSet<string>();
        int warns = 0;
        foreach (ComboHUD.HudRow r in lay.rows)
        {
            managed.Add(r.name); names.Add(r.name); rects.Add(new Rect(r.x, r.y, r.w, r.h));
            if (r.x < -0.5f || r.x + r.w > 700.5f || r.y + r.h > lay.height + 0.5f) { warns++; report.AppendLine("  WARN text row leaves the panel: " + r.name); }
        }
        var c = new Vector3[4];
        foreach (Text t in hud.GetComponentsInChildren<Text>(true))
        {
            if (t.name == "LiquidatedFlash" || Under(t.transform, hud.transform, "SandboxBanner") || Under(t.transform, hud.transform, "LockedHintStrip")) continue;
            if (managed.Contains(t.name))
            {
                if (t.fontSize < 28) { warns++; report.AppendLine("  WARN " + t.name + " font " + t.fontSize + " px is below 28"); }
                continue;
            }
            t.rectTransform.GetWorldCorners(c);
            Vector3 tl = rt.InverseTransformPoint(c[1]), br = rt.InverseTransformPoint(c[3]);
            names.Add(t.name); rects.Add(new Rect(tl.x - rt.rect.xMin, rt.rect.yMax - tl.y + shift, br.x - tl.x, tl.y - br.y));
        }
        for (int i = 0; i < rects.Count; i++)
            for (int j = i + 1; j < rects.Count; j++)
            {
                bool popups = (names[i] == "JudgementPopup" && names[j] == "MissPopup") || (names[i] == "MissPopup" && names[j] == "JudgementPopup");
                if (popups || !Overlaps(rects[i], rects[j])) continue;
                warns++;
                report.AppendLine("  WARN text rects overlap on the Combo HUD: " + names[i] + " [" + rects[i].yMin.ToString("0") + ".." + rects[i].yMax.ToString("0") + "] / "
                                  + names[j] + " [" + rects[j].yMin.ToString("0") + ".." + rects[j].yMax.ToString("0") + "]");
            }
        return warns;
    }

    [MenuItem("Tools/Suhaas/Audit headset layout (all text sizes)")]
    public static void AuditAllSizesMenu()
    {
        ComboTextSize keep = ComboAccessibility.TextSize;
        var all = new StringBuilder();
        int total = 0;
        foreach (ComboTextSize size in new[] { ComboTextSize.Normal, ComboTextSize.Large, ComboTextSize.ExtraLarge })
        {
            ComboAccessibility.SetSizeForAudit(size);
            List<Element> list = Collect();
            if (list.Count == 0) break;
            int warns = Run(list);
            var textReport = new StringBuilder();
            int textWarns = CheckHudTextRects(textReport);
            total += warns + textWarns;
            all.AppendLine(Table(list, "Headset layout audit, text size " + ComboAccessibility.SizeName + " (" + ComboTheme.Scale.ToString("0.00") + "x): " + (warns + textWarns) + " WARN(s)"));
            all.AppendLine("Combo HUD text rect overlap check: " + textWarns + " WARN(s)");
            all.Append(textReport);
        }
        ComboAccessibility.SetSizeForAudit(keep);
        Debug.Log("Layout audit at all three text sizes: " + total + " WARN(s) in total\n" + all);
    }

    [MenuItem("Tools/Suhaas/Audit headset layout")]
    public static void AuditMenu()
    {
        List<Element> list = Collect();
        if (list.Count == 0) return;
        int warns = Run(list);
        var textReport = new StringBuilder();
        int textWarns = CheckHudTextRects(textReport);
        Debug.Log(Table(list, "Headset layout audit: " + (warns + textWarns) + " WARN(s)") + "Combo HUD text rect overlap check: " + textWarns + " WARN(s)\n" + textReport);
    }

    // ---------------------------------------------------------------- scene gizmo

    private const string GizmoPref = "EVF.layoutAuditGizmo";
    private static List<Element> gizmoCache;
    private static double gizmoCacheTime;

    [InitializeOnLoadMethod]
    private static void RegisterGizmo()
    {
        SceneView.duringSceneGui -= DrawGizmo;
        SceneView.duringSceneGui += DrawGizmo;
    }

    [MenuItem("Tools/Suhaas/Layout audit gizmo")]
    private static void ToggleGizmo()
    {
        EditorPrefs.SetBool(GizmoPref, !EditorPrefs.GetBool(GizmoPref, false));
        SceneView.RepaintAll();
    }

    [MenuItem("Tools/Suhaas/Layout audit gizmo", true)]
    private static bool ToggleGizmoValidate()
    {
        Menu.SetChecked("Tools/Suhaas/Layout audit gizmo", EditorPrefs.GetBool(GizmoPref, false));
        return true;
    }

    private static void DrawGizmo(SceneView view)
    {
        if (!EditorPrefs.GetBool(GizmoPref, false)) return;
        GameObject rigGo = GameObject.Find("Daryl_MovementRig");
        if (rigGo == null) return;
        Transform rig = rigGo.transform;
        Vector3 head = rig.TransformPoint(Head);
        Vector3 fwd = rig.forward, up = rig.up, right = rig.right;

        // 100 degree headset view cone and 30 degree comfort cone
        DrawCone(head, fwd, up, right, 50f, 3f, new Color(0.3f, 0.7f, 1f, 0.9f));
        DrawCone(head, fwd, up, right, 15f, 3f, new Color(0.3f, 1f, 0.4f, 0.9f));
        Handles.color = Color.white;
        Handles.Label(head + fwd * 3f + up * (3f * Mathf.Tan(50f * Mathf.Deg2Rad)), "100 deg view");
        Handles.Label(head + fwd * 3f + up * (3f * Mathf.Tan(15f * Mathf.Deg2Rad)), "30 deg comfort");

        // the audited elements (refreshed twice a second)
        if (gizmoCache == null || EditorApplication.timeSinceStartup - gizmoCacheTime > 0.5)
        {
            gizmoCache = Collect();
            Run(gizmoCache);
            gizmoCacheTime = EditorApplication.timeSinceStartup;
        }
        foreach (Element e in gizmoCache)
        {
            Handles.color = e.Verdict == "WARN" ? new Color(1f, 0.3f, 0.2f) : e.Kind == Kind.Target ? new Color(1f, 0.85f, 0.2f) : new Color(0.6f, 1f, 0.6f);
            var pts = new Vector3[5];
            for (int i = 0; i < 4; i++) pts[i] = rig.TransformPoint(e.Corners[i]);
            pts[4] = pts[0];
            Handles.DrawAAPolyLine(3f, pts);
            Handles.Label(rig.TransformPoint(e.Center), e.Name);
        }
    }

    private static void DrawCone(Vector3 head, Vector3 fwd, Vector3 up, Vector3 right, float halfAngle, float length, Color c)
    {
        Handles.color = c;
        float r = length * Mathf.Tan(halfAngle * Mathf.Deg2Rad);
        Vector3 centre = head + fwd * length;
        Handles.DrawWireDisc(centre, fwd, r);
        Handles.DrawWireDisc(head + fwd * (length * 0.5f), fwd, r * 0.5f);
        for (int i = 0; i < 4; i++)
        {
            float a = i * Mathf.PI * 0.5f;
            Handles.DrawLine(head, centre + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * r);
        }
    }
}
