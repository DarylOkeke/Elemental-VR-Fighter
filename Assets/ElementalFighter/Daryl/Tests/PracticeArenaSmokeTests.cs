#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class PracticeArenaSmokeTests
{
    const string ScenePath = "Assets/ElementalFighter/Daryl/PracticeArena.unity";
    Scene scene;

    [UnityTearDown]
    public IEnumerator UnloadPractice()
    {
        if (scene.IsValid() && scene.isLoaded)
            yield return SceneManager.UnloadSceneAsync(scene);
    }

    [Test]
    public void RangeStationPrefabsHaveState()
    {
        foreach (string title in new[] { "Bell", "Rail", "Tether", "Core", "Feeder" })
        {
            string path = $"Assets/ElementalFighter/Daryl/Resources/PracticeStations/{title}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            Assert.IsNotNull(prefab.GetComponent<PracticeStationState>(), title);
        }
        Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Shader>(
            "Assets/ElementalFighter/Daryl/Resources/PracticeOutline.shader"));
    }

    [UnityTest]
    public IEnumerator GuidedRoomTeachesHealAndRequiresASideDodge()
    {
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
            new LoadSceneParameters(LoadSceneMode.Additive));
        scene = SceneManager.GetSceneByPath(ScenePath);
        PracticeArena arena = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            arena = root.GetComponentInChildren<PracticeArena>();
            if (arena != null) break;
        }

        Assert.IsNotNull(arena);
        float readyDeadline = Time.realtimeSinceStartup + 8f;
        while (arena.transform.Find("Test floor") == null && Time.realtimeSinceStartup < readyDeadline)
            yield return null;
        Assert.IsNotNull(arena.transform.Find("Test floor"), "practice room did not initialize");
        Vector3 spawn = arena.rig.position;
        arena.dash.TryDash();
        Assert.IsFalse(arena.dash.IsDashing, "dash must be locked at Welcome");
        arena.SendMessage("UseShot");
        arena.view.transform.rotation = Quaternion.identity;
        arena.dash.TryDash();
        Assert.IsTrue(arena.dash.IsDashing, "Start must unlock the dash");
        yield return new WaitForSeconds(.35f);
        Assert.Greater(Vector3.Distance(spawn, arena.rig.position), .25f);

        arena.SendMessage("UseShot");
        float deadline = Time.realtimeSinceStartup + 4f;
        while (arena.health.CurrentHealth == 100f && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.AreEqual(75f, arena.health.CurrentHealth);
        yield return null;
        Vector3 beforeKit = arena.rig.position;
        arena.SendMessage("UseKit");
        Assert.AreEqual(100f, arena.health.CurrentHealth);
        Assert.AreEqual(beforeKit, arena.rig.position, "a kit heals without moving the rig");

        var round = arena.transform.Find("Training round").gameObject;
        var prompt = arena.transform.Find("Training prompt").gameObject;
        var lessonHelp = typeof(PracticeArena).GetMethod("LessonHelp",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        while (arena.dash.CooldownRemaining > 0f) yield return null;
        arena.view.transform.rotation = Quaternion.identity;
        arena.SendMessage("UseShot");
        yield return WaitForRound(round, true);
        arena.dash.TryDash();
        yield return WaitForRound(round, false);
        Assert.IsFalse(((string)lessonHelp.Invoke(arena, null)).Contains("Training complete"), "a forward dash cannot score");

        arena.SendMessage("UseReset");
        Assert.AreEqual(spawn, arena.rig.position);
        arena.SendMessage("UseShot");
        yield return WaitForRound(round, true);
        arena.view.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
        arena.dash.TryDash();
        yield return WaitForRound(round, false);
        Assert.AreEqual(100f, arena.health.CurrentHealth);
        StringAssert.Contains("Training complete", (string)lessonHelp.Invoke(arena, null));
        arena.SendMessage("UseShot");
        Assert.IsFalse(prompt.activeInHierarchy, "free practice closes the tutorial");
    }

    static IEnumerator WaitForRound(GameObject round, bool active)
    {
        float deadline = Time.realtimeSinceStartup + 4f;
        while (round.activeSelf != active && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.AreEqual(active, round.activeSelf);
        yield return null;
    }
}
#endif
