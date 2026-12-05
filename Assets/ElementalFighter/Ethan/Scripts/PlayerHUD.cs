using Photon.Pun;
using TMPro;
using UnityEngine;

/// Wrist display for the LOCAL player: role, what the trigger does, health, mana, team essence, and the last ability message.
public class PlayerHUD : MonoBehaviour
{
    [SerializeField] TMP_Text roleText, abilityText, healthText, manaText, essenceText, messageText;
    [SerializeField] float messageSeconds = 3f;

    PlayerStats mine;
    string lastMessage = "";
    float messageUntil;

    void OnEnable() { RoleAbilities.Message += OnMessage; }
    void OnDisable() { RoleAbilities.Message -= OnMessage; }

    void OnMessage(string m) { lastMessage = m; messageUntil = Time.time + messageSeconds; }

    void Update()
    {
        if (mine == null)
        {
            foreach (var s in PlayerStats.All) if (s.photonView.IsMine) { mine = s; break; }
            if (mine == null) { Set(roleText, "Waiting to spawn..."); return; }
        }

        var owner = mine.photonView.Owner;
        var role = RoleManager.GetRole(owner);
        int team = RoleManager.GetTeam(owner);

        if (!role.HasValue) { Set(roleText, "Assigning role..."); Set(abilityText, ""); }
        else
        {
            var abilities = mine.GetComponent<RoleAbilities>();
            Set(roleText, $"{role.Value}  (Team {team + 1})");
            Set(abilityText, "Trigger: " + abilities.Describe(RoleAbilities.AbilityFor(role.Value)));
        }

        Set(healthText, $"Health  {mine.Health:0} / {mine.maxHealth:0}");
        Set(manaText, $"Mana  {mine.Mana:0} / {mine.maxMana:0}");
        Set(essenceText, (SharedResources.Instance != null && team >= 0) ? $"Team essence  {SharedResources.Instance.Get(team):0}" : "");
        Set(messageText, Time.time < messageUntil ? lastMessage : "");
    }

    static void Set(TMP_Text t, string s) { if (t != null && t.text != s) t.text = s; }
}
