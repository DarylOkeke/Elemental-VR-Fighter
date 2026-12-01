using System;
using UnityEngine;

public struct HitEvent
{
    public GameObject Attacker;
    public GameObject Target;
    public ElementType Element;
    public float Damage;

    public HitEvent(GameObject attacker, GameObject target, ElementType element, float damage)
    {
        Attacker = attacker;
        Target = target;
        Element = element;
        Damage = damage;
    }
}

public static class CombatEvents
{
    public static event Action<HitEvent> OnHit;

    public static void RaiseHit(HitEvent hitEvent)
    {
        if (OnHit != null)
        {
            OnHit.Invoke(hitEvent);
        }
    }
}