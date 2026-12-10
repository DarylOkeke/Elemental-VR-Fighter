using System.Linq;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Head-following world HUD, black text with a thin white outline.
///  - Waiting / Countdown / RoundOver / MatchOver: text in the middle.
///  - Countdown / Fighting / RoundOver: two health BARS (you = green, opponent = red) in the upper-left corner.
///    During Fighting the middle of the view is empty.
/// </summary>
public class MatchHUD : MonoBehaviour
{
    public TMP_Text banner, info, score;
    public bool debug = true;                 // one-line state readout; untick when the damage bug is gone
    public float distance = 2.2f;
    public float heightOffset = -0.05f;
    public float follow = 10f;
    public Vector2 cornerMeters = new Vector2(-1.4f, 0.8f); // top-left of the bars, relative to the HUD center
    public float barWidth = 420f, barHeight = 40f;
    public float maxHealth = 100f;

    RectTransform cornerRoot, barsRoot;
    Image youFill, oppFill;
    TextMeshProUGUI youLabel, oppLabel, roundText, debugText;
    float youShown = 1f, oppShown = 1f;

    void Awake()
    {
        foreach (Image img in GetComponentsInChildren<Image>(true)) img.enabled = false; // no panels
        Style(banner); Style(info); Style(score);
        BuildCorner();
    }

    // ------------------------------------------------------------------ build

    static void Style(TMP_Text t)
    {
        if (t == null) return;
        t.color = Color.black;
        t.outlineColor = Color.white;
        t.outlineWidth = 0.22f;
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    TextMeshProUGUI NewText(string name, Transform parent, float size, TextAlignmentOptions align)
    {
        RectTransform rt = NewRect(name, parent);
        TextMeshProUGUI t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.fontSize = size;
        t.alignment = align;
        t.raycastTarget = false;
        Style(t);
        return t;
    }

    void BuildCorner()
    {
        cornerRoot = NewRect("Corner", transform);
        cornerRoot.anchorMin = cornerRoot.anchorMax = new Vector2(0.5f, 0.5f);
        cornerRoot.pivot = new Vector2(0f, 1f);
        cornerRoot.sizeDelta = new Vector2(barWidth, 200f);
        cornerRoot.anchoredPosition = cornerMeters / Mathf.Max(0.0001f, transform.lossyScale.x);

        barsRoot = NewRect("Bars", cornerRoot);
        barsRoot.anchorMin = barsRoot.anchorMax = new Vector2(0f, 1f);
        barsRoot.pivot = new Vector2(0f, 1f);
        barsRoot.anchoredPosition = Vector2.zero;
        barsRoot.sizeDelta = new Vector2(barWidth, 140f);

        float row = barHeight + 12f;
        youFill = MakeBar("You", 0f, new Color(0.2f, 0.8f, 0.3f), out youLabel);
        oppFill = MakeBar("Opp", row, new Color(0.9f, 0.25f, 0.2f), out oppLabel);

        roundText = NewText("Round", barsRoot, 30f, TextAlignmentOptions.TopLeft);
        PlaceTop(roundText.rectTransform, row * 2f, barWidth * 1.6f, 44f);

        debugText = NewText("Debug", cornerRoot, 20f, TextAlignmentOptions.TopLeft);
        PlaceTop(debugText.rectTransform, row * 2f + 46f, barWidth * 2.4f, 30f);
    }

    static void PlaceTop(RectTransform rt, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(0f, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    Image MakeBar(string name, float y, Color fillColor, out TextMeshProUGUI label)
    {
        RectTransform bg = NewRect(name + "Bar", barsRoot);
        PlaceTop(bg, y, barWidth, barHeight);
        Image bgImg = bg.gameObject.AddComponent<Image>();
        bgImg.color = new Color(0.88f, 0.88f, 0.88f, 0.92f);
        bgImg.raycastTarget = false;

        RectTransform fill = NewRect("Fill", bg);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = Vector2.one;
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        Image fillImg = fill.gameObject.AddComponent<Image>();
        fillImg.color = fillColor;
        fillImg.raycastTarget = false;

        label = NewText("Label", bg, 28f, TextAlignmentOptions.Center);
        RectTransform lr = label.rectTransform;
        lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one;
        lr.offsetMin = lr.offsetMax = Vector2.zero;
        return fillImg;
    }

    static void SetFill(Image fill, float pct)
    {
        fill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(pct), 1f);
    }

    // ------------------------------------------------------------------ update

    void LateUpdate()
    {
        FollowHead();

        MatchManager m = MatchManager.Instance;
        if (m == null || !PhotonNetwork.InRoom)
        {
            SetCenter("", "", "");
            barsRoot.gameObject.SetActive(false);
            debugText.text = "";
            return;
        }

        Player me = PhotonNetwork.LocalPlayer;
        Player opp = m.Fighters().FirstOrDefault(p => p.ActorNumber != me.ActorNumber);
        int myW = m.Wins(me.ActorNumber);
        int opW = opp != null ? m.Wins(opp.ActorNumber) : 0;
        string rounds = "Rounds  You " + myW + " - " + opW + " Opp   (first to " + m.RoundsToWin + ")";
        double age = m.StateAge;
        bool bars = false;
        string roundLine = "";

        switch (m.State)
        {
            case MatchState.Waiting:
                {
                    int f = m.Fighters().Count;
                    int ready = m.Fighters().Count(MatchManager.IsReady);
                    SetCenter(f < m.MinFighters ? "Waiting for opponent..." : "Touch READY when set",
                              "Ready " + ready + "/" + f + "   -   warm up, nobody can be hurt yet", "");
                    break;
                }
            case MatchState.Countdown:
                {
                    int left = Mathf.CeilToInt(m.CountdownSeconds - (float)age);
                    SetCenter(left > 0 ? left.ToString() : "FIGHT!", "Round " + m.Round, "");
                    bars = true;
                    roundLine = "Round " + m.Round + "    " + myW + " - " + opW;
                    break;
                }
            case MatchState.Fighting:
                {
                    float t = Mathf.Max(0f, m.RoundSeconds - (float)age);
                    string time = Mathf.FloorToInt(t / 60f) + ":" + Mathf.FloorToInt(t % 60f).ToString("00");
                    SetCenter(age < 1.0 ? "FIGHT!" : "", "", ""); // middle stays clear
                    bars = true;
                    roundLine = "Round " + m.Round + "    " + myW + " - " + opW + "    " + time;
                    break;
                }
            case MatchState.RoundOver:
                {
                    string b = m.LastRoundWinner < 0 ? "DRAW" : (m.LastRoundWinner == me.ActorNumber ? "ROUND WON" : "ROUND LOST");
                    SetCenter(b, "Next round starting...", rounds);
                    bars = true;
                    roundLine = "Round " + m.Round + "    " + myW + " - " + opW;
                    break;
                }
            case MatchState.MatchOver:
                {
                    bool won = m.LastRoundWinner == me.ActorNumber;
                    string stats = "Damage dealt   You " + Mathf.RoundToInt(m.Dealt(me)) +
                                   (opp != null ? "   |   Opp " + Mathf.RoundToInt(m.Dealt(opp)) : "");
                    SetCenter(won ? "VICTORY" : "DEFEAT", stats + "\n" + rounds, "Touch REMATCH (both players) or BACK TO LOBBY");
                    break;
                }
        }

        barsRoot.gameObject.SetActive(bars);
        if (bars)
        {
            float myHp = m.HealthOf(me);
            float opHp = opp != null ? m.HealthOf(opp) : maxHealth;
            youShown = Mathf.MoveTowards(youShown, myHp / maxHealth, Time.deltaTime * 2f);
            oppShown = Mathf.MoveTowards(oppShown, opHp / maxHealth, Time.deltaTime * 2f);
            SetFill(youFill, youShown);
            SetFill(oppFill, oppShown);
            youLabel.text = "YOU  " + Mathf.CeilToInt(myHp);
            oppLabel.text = "OPP  " + (opp != null ? Mathf.CeilToInt(opHp).ToString() : "-");
            roundText.text = roundLine;
        }

        debugText.text = debug ? m.DebugLine() : "";
    }

    void SetCenter(string b, string i, string s)
    {
        if (banner != null) banner.text = b;
        if (info != null) info.text = i;
        if (score != null) score.text = s;
    }

    void FollowHead()
    {
        LocalRigReferences rig = LocalRigReferences.Instance;
        if (rig == null || rig.head == null) return;
        Vector3 f = rig.head.forward; f.y = 0f;
        if (f.sqrMagnitude < 0.01f) f = Vector3.forward;
        f.Normalize();
        Vector3 target = rig.head.position + f * distance + Vector3.up * heightOffset;
        transform.position = Vector3.Lerp(transform.position, target, 1f - Mathf.Exp(-follow * Time.deltaTime));
        Vector3 look = transform.position - rig.head.position;
        if (look.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(look);
    }
}