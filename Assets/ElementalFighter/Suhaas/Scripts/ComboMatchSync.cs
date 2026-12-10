using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Ties the combo HUD and state to the multiplayer match: the HUD shows in every state (so it can be
/// tried alone in Waiting, and shows its combo report in RoundOver and MatchOver), and entering Countdown resets the combo, the meter and the resources. Reads MatchManager only; it never touches any bender or
/// ultimate component, and hides the HUD by switching its Canvas components (the HUD's own scripts keep running).
/// </summary>
public class ComboMatchSync : MonoBehaviour
{
    private GameObject hud;
    private ComboResources resources;
    private readonly List<Canvas> canvases = new List<Canvas>();
    private bool shown = true;
    private bool applied;
    private MatchState? lastState;
    private float nextRecheck;

    public void Init(GameObject hudRoot, ComboResources res)
    {
        hud = hudRoot;
        resources = res != null ? res : GetComponent<ComboResources>();
        Evaluate();
    }

    private void Awake()
    {
        if (resources == null) resources = GetComponent<ComboResources>();
    }

    private void Update() { Evaluate(); }

    private void Evaluate()
    {
        MatchManager mm = MatchManager.Instance;
        MatchState? state = mm != null ? mm.State : (MatchState?)null;

        if (state == MatchState.Countdown && lastState != MatchState.Countdown) ResetCombo();
        lastState = state;

        bool show = true;   // the compact HUD turns into the combo report in RoundOver / MatchOver, so it stays visible
        // While hidden, re-apply about once a second in case the HUD created a new canvas of its own.
        if (!applied || show != shown || (!show && Time.unscaledTime >= nextRecheck))
        {
            shown = show;
            applied = true;
            nextRecheck = Time.unscaledTime + 1f;
            Apply(show);
        }
    }

    private void ResetCombo()
    {
        if (resources != null) { resources.ResetAll(); return; }
        ComboTracker tracker = GetComponent<ComboTracker>();
        if (tracker != null) tracker.ResetAll();
        UltimateMeter meter = GetComponent<UltimateMeter>();
        if (meter != null) meter.ResetMeter();
    }

    private void Apply(bool show)
    {
        if (hud == null) return;
        canvases.Clear();
        hud.GetComponentsInChildren(true, canvases);
        for (int i = 0; i < canvases.Count; i++)
            if (canvases[i] != null && canvases[i].enabled != show) canvases[i].enabled = show;
    }
}
