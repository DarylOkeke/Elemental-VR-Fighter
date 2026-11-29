using UnityEngine;
using UnityEngine.InputSystem;

public class BendingDebugTester : MonoBehaviour
{
    public GestureRecognizer recognizer;
    public ElementSelectionMenu menu;

    private void OnEnable()
    {
        CombatEvents.OnHit += LogHit;
    }

    private void OnDisable()
    {
        CombatEvents.OnHit -= LogHit;
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        if (keyboard.digit1Key.wasPressedThisFrame)
        {
            menu.SelectFire();
        }

        if (keyboard.digit2Key.wasPressedThisFrame)
        {
            menu.SelectWater();
        }

        if (keyboard.digit3Key.wasPressedThisFrame)
        {
            menu.SelectEarth();
        }

        if (keyboard.digit4Key.wasPressedThisFrame)
        {
            menu.SelectAir();
        }

        // Simulate Attack gesture (Chest -> Forward)
        if (keyboard.spaceKey.wasPressedThisFrame)
        {
            recognizer.RegisterZoneHit("Chest");
            recognizer.RegisterZoneHit("Forward");
        }

        // Simulate Shield gesture (Low -> Chest)
        if (keyboard.eKey.wasPressedThisFrame)
        {
            recognizer.RegisterZoneHit("Low");
            recognizer.RegisterZoneHit("Chest");
        }

        // Simulate Ultimate gesture (Low -> Chest -> Up)
        if (keyboard.qKey.wasPressedThisFrame)
        {
            recognizer.RegisterZoneHit("Low");
            recognizer.RegisterZoneHit("Chest");
            recognizer.RegisterZoneHit("Up");
        }
    }

    private void LogHit(HitEvent hit)
    {
        Debug.Log($"[CombatEvents] HitEvent fired! {hit.Attacker.name} hit {hit.Target.name} with {hit.Element} for {hit.Damage} dmg.");
    }
}