using UnityEngine;
using UnityEngine.InputSystem;

public class ComboDebugTester : MonoBehaviour
{
    public GameObject owner;
    public GameObject enemy;
    public ComboTracker tracker;
    public UltimateMeter meter;
    public float damage = 10f;

    private string lastUltimate = "(none yet)";

    private void Awake()
    {
        if (tracker == null) tracker = FindAnyObjectByType<ComboTracker>();
        if (meter == null) meter = FindAnyObjectByType<UltimateMeter>();
    }

    private void Update()
    {
        Keyboard k = Keyboard.current;
        if (k == null) return;

        if (k.digit1Key.wasPressedThisFrame) Hit(ElementType.Fire);
        if (k.digit2Key.wasPressedThisFrame) Hit(ElementType.Water);
        if (k.digit3Key.wasPressedThisFrame) Hit(ElementType.Earth);
        if (k.digit4Key.wasPressedThisFrame) Hit(ElementType.Air);
        if (k.eKey.wasPressedThisFrame)
            CombatEvents.RaiseHit(new HitEvent(enemy, owner, ElementType.Fire, damage)); // must NOT count
        if (k.uKey.wasPressedThisFrame)
        {
            bool ok = meter.TryActivateUltimate();
            lastUltimate = ok ? "ACTIVATED (t=" + Time.time.ToString("F1") + ")" : "REFUSED - meter not full";
        }
        if (k.rKey.wasPressedThisFrame)
        {
            tracker.ResetAll();
            meter.ResetMeter();
            lastUltimate = "(reset)";
        }
    }

    private void Hit(ElementType e) { CombatEvents.RaiseHit(new HitEvent(owner, enemy, e, damage)); }

    private void OnGUI()
    {
        GUI.matrix = Matrix4x4.Scale(Vector3.one * 2f);
        string text =
            "Combo: " + tracker.CurrentCombo + "\n" +
            "Max combo: " + tracker.MaxCombo + "\n" +
            "Meter: " + (meter.Normalized * 100f).ToString("F0") + "%\n" +
            "Total damage: " + tracker.TotalDamageDealt + "\n" +
            "Last element: " + (tracker.HasHit ? tracker.LastElement.ToString() : "-") + "\n" +
            "Last U: " + lastUltimate + "\n\n" +
            "1-4 hit F/W/E/A | E enemy hits owner (ignored) | U ultimate | R reset";
        GUI.Box(new Rect(10, 10, 420, 150), text);
    }
}
