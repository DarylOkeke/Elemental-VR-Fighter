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
    public IEnumerator GuidedRoomReachesARealHitAndReset()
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
        yield return null;
        Vector3 spawn = arena.rig.position;
        arena.dash.TryDash();
        Assert.IsFalse(arena.dash.IsDashing, "dash must be locked at Welcome");
        arena.SendMessage("UseShot");
        arena.view.transform.rotation = Quaternion.identity;
        arena.dash.TryDash();
        Assert.IsTrue(arena.dash.IsDashing, "Start must unlock the dash");
        yield return new WaitForSeconds(.35f);
        Assert.Greater(Vector3.Distance(spawn, arena.rig.position), .25f);

        arena.SendMessage("UseShot"); // continue to the hit station
        arena.SendMessage("UseShot"); // launch an actual fixture shot
        float deadline = Time.realtimeSinceStartup + 4f;
        while (arena.health.CurrentHealth == 100f && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.AreEqual(75f, arena.health.CurrentHealth);
        yield return null;
        arena.SendMessage("UseShot"); // continue to reset
        arena.SendMessage("UseReset");
        Assert.AreEqual(100f, arena.health.CurrentHealth);
        Assert.AreEqual(spawn, arena.rig.position);
        Assert.AreEqual(0f, arena.dash.CooldownRemaining);
    }
}
#endif
