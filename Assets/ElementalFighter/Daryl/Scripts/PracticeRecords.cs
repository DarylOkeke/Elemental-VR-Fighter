using System;
using System.Globalization;
using UnityEngine;

public sealed class PracticeRecords : MonoBehaviour
{
    private const string SaveKey = "ElementalFighter.PracticeRecords.v1";
    private const int Ward = 1;
    private const int Focus = 2;
    private const int Survival = 4;
    private const int All = Ward | Focus | Survival;

    private readonly GameObject[] trophies = new GameObject[3];
    private Transform display;
    private string storageKey = SaveKey;
    private int flags;
    private int bestDodges;

    public string StorageStatus { get; private set; } = "No saved record";
    public string Status =>
        $"Trophies: {((flags & Ward) != 0 ? "Ward" : "-")} / " +
        $"{((flags & Focus) != 0 ? "Focus" : "-")} / " +
        $"{((flags & Survival) != 0 ? "Survival" : "-")}   Best: {bestDodges} dodges";

    public void Initialize(Transform room, string key = SaveKey)
    {
        if (display != null || room == null) return;

        storageKey = string.IsNullOrWhiteSpace(key) ? SaveKey : key;
        display = new GameObject("Practice trophy shelf").transform;
        display.SetParent(room, false);
        display.localPosition = new Vector3(2.73f, -.02f, -.90f);
        CreateDisplay(0, "Ward trophy", new Color(.25f, .86f, .96f));
        CreateDisplay(1, "Focus trophy", new Color(.73f, .50f, .98f));
        CreateDisplay(2, "Survival trophy", new Color(.97f, .72f, .24f));
        RefreshTrophies();
        StorageStatus = PlayerPrefs.HasKey(storageKey) ? "Saved record available" : "No saved record";
    }

    public void SetVisible(bool visible)
    {
        if (display != null && display.gameObject.activeSelf != visible) display.gameObject.SetActive(visible);
    }

    public void Observe(bool blocked, bool traded, bool cleared, int dodges)
    {
        int updated = AwardFlags(flags, blocked, traded, cleared);
        int best = Math.Max(bestDodges, dodges);
        if (updated == flags && best == bestDodges) return;

        flags = updated;
        bestDodges = best;
        StorageStatus = "Unsaved record";
        RefreshTrophies();
    }

    public void Save()
    {
        try
        {
            if (flags == 0 && bestDodges == 0)
            {
                StorageStatus = "Earn a trophy or set a score before saving";
                return;
            }

            int savedFlags = flags;
            int savedBest = bestDodges;
            if (TryDecode(PlayerPrefs.GetString(storageKey, ""), out int oldFlags, out int oldBest))
            {
                savedFlags |= oldFlags;
                savedBest = Math.Max(savedBest, oldBest);
            }

            PlayerPrefs.SetString(storageKey, $"1:{savedFlags.ToString(CultureInfo.InvariantCulture)}:{savedBest.ToString(CultureInfo.InvariantCulture)}");
            PlayerPrefs.Save();
            StorageStatus = savedFlags == flags && savedBest == bestDodges
                ? "Practice record saved"
                : "Record saved; reload to view all trophies";
        }
        catch (PlayerPrefsException)
        {
            StorageStatus = "Could not save practice record";
        }
    }

    public void Reload()
    {
        if (!PlayerPrefs.HasKey(storageKey))
        {
            StorageStatus = "No saved record";
            return;
        }

        if (!TryDecode(PlayerPrefs.GetString(storageKey), out int savedFlags, out int savedBest))
        {
            StorageStatus = "Could not read saved record";
            return;
        }

        flags = savedFlags;
        bestDodges = savedBest;
        RefreshTrophies();
        StorageStatus = "Saved trophies and best reloaded";
    }

    private static int AwardFlags(int current, bool blocked, bool traded, bool cleared)
    {
        if (blocked) current |= Ward;
        if (traded) current |= Focus;
        if (cleared) current |= Survival;
        return current;
    }

    private static bool TryDecode(string snapshot, out int savedFlags, out int savedBest)
    {
        savedFlags = 0;
        savedBest = 0;
        if (string.IsNullOrEmpty(snapshot)) return false;
        var parts = snapshot.Split(':');
        return parts.Length == 3 && parts[0] == "1" &&
            int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out savedFlags) &&
            (savedFlags & ~All) == 0 &&
            int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out savedBest);
    }

    private void RefreshTrophies()
    {
        for (int i = 0; i < trophies.Length; i++)
            if (trophies[i] != null) trophies[i].SetActive((flags & (1 << i)) != 0);
    }

    private void CreateDisplay(int index, string title, Color color)
    {
        Vector3 place = Vector3.forward * (.74f * index);
        Piece(display, PrimitiveType.Cube, place + Vector3.up * .09f,
            new Vector3(.54f, .18f, .54f), Vector3.zero, new Color(.17f, .21f, .28f));
        var trophy = new GameObject(title);
        trophy.transform.SetParent(display, false);
        trophy.transform.localPosition = place;
        trophies[index] = trophy;
        var parent = trophy.transform;

        if (index == 0)
        {
            Piece(parent, PrimitiveType.Cube, new Vector3(0, .50f, 0),
                new Vector3(.13f, .40f, .40f), new Vector3(45f, 0, 0), color);
            Piece(parent, PrimitiveType.Sphere, new Vector3(.08f, .50f, 0),
                Vector3.one * .14f, Vector3.zero, Color.white);
        }
        else if (index == 1)
        {
            Piece(parent, PrimitiveType.Cube, new Vector3(0, .50f, 0),
                Vector3.one * .29f, new Vector3(45f, 30f, 45f), color);
            Piece(parent, PrimitiveType.Sphere, new Vector3(.10f, .80f, .15f),
                Vector3.one * .09f, Vector3.zero, color);
        }
        else
        {
            Piece(parent, PrimitiveType.Cylinder, new Vector3(0, .33f, 0),
                new Vector3(.13f, .14f, .13f), Vector3.zero, color);
            Piece(parent, PrimitiveType.Sphere, new Vector3(0, .56f, 0),
                new Vector3(.35f, .27f, .39f), Vector3.zero, color);
            Piece(parent, PrimitiveType.Capsule, new Vector3(0, .56f, .21f),
                new Vector3(.09f, .11f, .09f), new Vector3(-35f, 0, 0), color);
            Piece(parent, PrimitiveType.Capsule, new Vector3(0, .56f, -.21f),
                new Vector3(.09f, .11f, .09f), new Vector3(35f, 0, 0), color);
        }

        trophy.SetActive(false);
    }

    private static void Piece(Transform parent, PrimitiveType kind, Vector3 position,
        Vector3 scale, Vector3 angle, Color color)
    {
        var part = GameObject.CreatePrimitive(kind);
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        part.transform.localEulerAngles = angle;

        var collider = part.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        var properties = new MaterialPropertyBlock();
        properties.SetColor("_BaseColor", color);
        properties.SetColor("_Color", color);
        part.GetComponent<Renderer>().SetPropertyBlock(properties);
    }

    private void OnDestroy()
    {
        if (display != null) Destroy(display.gameObject);
    }
}
