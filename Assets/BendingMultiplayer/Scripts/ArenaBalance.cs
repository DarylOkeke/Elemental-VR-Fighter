using System;
using System.Collections.Generic;
using System.Reflection;
using Photon.Pun;
using UnityEngine;

/// <summary>
/// One place to tune the fight. Goes on the local rig (FighterRig adds it); select the rig in the scene/prefab
/// to edit the numbers in the Inspector. Values are applied to everything this player owns: health, own attack damage,
/// own walls and the ultimate meter. Use -1 to leave a value exactly as the prefab has it.
/// Every player's own build applies its own numbers, so keep builds on the same values.
/// </summary>
public class ArenaBalance : MonoBehaviour
{
    [Header("Player")]
    [Tooltip("-1 = leave as is")] public float playerMaxHealth = -1f;

    [Header("Damage (multiplies the value on the prefab)")]
    public float allOrbDamageMultiplier = 1f;
    public float allUltimateDamageMultiplier = 1f;

    [Header("Orb damage per hit  (-1 = prefab value)")]
    public float fireOrb = -1f;
    public float waterOrb = -1f;
    public float earthOrb = -1f;
    public float airOrb = -1f;

    [Header("Ultimate damage per second  (-1 = prefab value)")]
    public float fireUltimate = -1f;   // thunderDamagePerSecond
    public float waterUltimate = -1f;  // iceDamagePerSecond
    public float earthUltimate = -1f;  // rockDamagePerSecond
    public float airUltimate = -1f;    // tornadoDamagePerSecond

    [Header("Wall health  (-1 = prefab value)")]
    public float fireWall = -1f;
    public float fireWallHardened = -1f;
    public float waterWall = -1f;
    public float iceWall = -1f;
    public float airWall = -1f;
    public float cloudWall = -1f;      // air wall once it has hardened into a cloud
    public float earthWall = -1f;
    public float earthWallHardened = -1f;

    [Header("Ultimate meter")]
    [Tooltip("1 = normal. 2 = ultimates come twice as fast")] public float meterGainMultiplier = 1f;
    [Tooltip("-1 = leave as is (default 100)")] public float meterMax = -1f;

    const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    readonly HashSet<MonoBehaviour> done = new HashSet<MonoBehaviour>();
    float next;

    void Update()
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + 0.5f;
        done.RemoveWhere(m => m == null);

        ApplyHealth();

        foreach (MonoBehaviour mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            string n = mb.GetType().Name;
            if (n == "UltimateMeter") { ApplyMeter(mb); continue; }
            if (done.Contains(mb)) continue;

            switch (n)
            {
                case "FireOrbMove":  Orb(mb, fireOrb); break;
                case "WaterOrbMove": Orb(mb, waterOrb); break;
                case "EarthOrbMove": Orb(mb, earthOrb); break;
                case "AirOrbMove":   Orb(mb, airOrb); break;

                case "FireUltimateController":  Ult(mb, "thunderDamagePerSecond", fireUltimate); break;
                case "WaterUltimateController": Ult(mb, "iceDamagePerSecond", waterUltimate); break;
                case "EarthUltimateController": Ult(mb, "rockDamagePerSecond", earthUltimate); break;
                case "AirUltimateController":   Ult(mb, "tornadoDamagePerSecond", airUltimate); break;

                case "FireWallShield":  Wall(mb, "wallHealth", fireWall, "hardenedWallHealth", fireWallHardened); break;
                case "WaterShieldWall": Wall(mb, "waterHealth", waterWall, "iceHealth", iceWall); break;
                case "AirShieldWall":   Wall(mb, "airHealth", airWall, "cloudHealth", cloudWall); break;
                case "EarthWallShield": Wall(mb, "softRockHealth", earthWall, "hardRockHealth", earthWallHardened); break;
            }
        }
    }

    // ------------------------------------------------------------------ apply

    void ApplyHealth()
    {
        if (playerMaxHealth <= 0f) return;
        MatchManager mm = MatchManager.Instance;
        if (mm != null && mm.FightingNow) return;                 // only between rounds, so a live fight never jumps
        if (PlayerHealth.Local != null) PlayerHealth.Local.maxHealth = playerMaxHealth;
        MatchHUD hud = FindFirstObjectByType<MatchHUD>(FindObjectsInactive.Include);
        if (hud != null) hud.maxHealth = playerMaxHealth;         // bars scale to the same number
    }

    void ApplyMeter(MonoBehaviour meter)
    {
        PropertyInfo gain = meter.GetType().GetProperty("GainMultiplier", F);
        if (gain != null && gain.CanWrite) gain.SetValue(meter, Mathf.Max(0f, meterGainMultiplier), null);
        if (meterMax > 0f) Set(meter, "maxMeter", meterMax);
    }

    void Orb(MonoBehaviour mb, float value)
    {
        done.Add(mb);
        float cur;
        if (!Get(mb, "damage", out cur)) return;
        Set(mb, "damage", (value >= 0f ? value : cur) * allOrbDamageMultiplier);
    }

    void Ult(MonoBehaviour mb, string field, float value)
    {
        done.Add(mb);
        float cur;
        if (!Get(mb, field, out cur)) return;
        Set(mb, field, (value >= 0f ? value : cur) * allUltimateDamageMultiplier);
    }

    void Wall(MonoBehaviour mb, string softField, float soft, string hardField, float hard)
    {
        done.Add(mb);
        float cur;
        if (soft >= 0f && Get(mb, softField, out cur))
        {
            Set(mb, softField, soft);
            Set(mb, "currentHealth", soft);       // the wall copied its health when it was built
        }
        if (hard >= 0f) Set(mb, hardField, hard);
    }

    // ------------------------------------------------------------------ reflection helpers

    static bool Get(object o, string name, out float v)
    {
        v = 0f;
        FieldInfo f = o.GetType().GetField(name, F);
        if (f == null || f.FieldType != typeof(float)) return false;
        v = (float)f.GetValue(o);
        return true;
    }

    static void Set(object o, string name, float v)
    {
        FieldInfo f = o.GetType().GetField(name, F);
        if (f != null && f.FieldType == typeof(float)) f.SetValue(o, v);
    }
}
