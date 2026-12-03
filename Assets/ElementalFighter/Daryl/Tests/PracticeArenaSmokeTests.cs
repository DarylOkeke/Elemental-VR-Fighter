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
    PracticeArena consoleArena;
    PracticeRecords consoleRecords;
    string testRecordKey;

    [UnityTearDown]
    public IEnumerator UnloadPractice()
    {
        if (scene.IsValid() && scene.isLoaded)
            yield return SceneManager.UnloadSceneAsync(scene);
        if (!string.IsNullOrEmpty(testRecordKey)) PlayerPrefs.DeleteKey(testRecordKey);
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

    [UnityTest]
    public IEnumerator ConsoleRunsToolsAndRestoresRecordInAFreshRoom()
    {
        testRecordKey = "ElementalFighter.Tests." + System.Guid.NewGuid().ToString("N");
        yield return OpenConsoleRoom();

        PressConsole("Shot");
        float deadline = Time.realtimeSinceStartup + 5f;
        while (consoleArena.health.CurrentHealth == 100f && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.AreEqual(75f, consoleArena.health.CurrentHealth, "Shot must fire a real dummy round");
        PressConsole("Reset");
        Assert.AreEqual(100f, consoleArena.health.CurrentHealth);
        Assert.AreEqual(new Vector3(0, 0, -3), consoleArena.rig.position);
        WalkToConsole();

        PressConsole("Comfort");
        var comfort = consoleArena.GetComponent<PracticeComfort>();
        Assert.IsTrue(comfort.VignetteEnabled);
        PressConsole("Comfort");
        Assert.IsFalse(comfort.VignetteEnabled);

        PressConsole("Hard");
        PressConsole("Start Survival");
        var trial = ArenaField<PracticeTrialStats>("trial");
        var survival = ArenaField<PracticeSurvival>("survival");
        Assert.IsTrue(trial.IsRunning);
        Assert.AreEqual("HARD", survival.Name);
        consoleArena.SendMessage("UseReset");
        Assert.IsFalse(trial.IsRunning);
        WalkToConsole();

        // seed a completed block separately from the console test
        consoleRecords.Observe(true, false, false, 2);
        PressConsole("Save");
        Assert.AreEqual("Practice record saved", consoleRecords.StorageStatus);
        Assert.IsTrue(PlayerPrefs.HasKey(testRecordKey));
        yield return SceneManager.UnloadSceneAsync(scene);
        yield return OpenConsoleRoom();
        StringAssert.Contains("Best: 0 dodges", consoleRecords.Status);
        Assert.AreEqual("Saved record available", consoleRecords.StorageStatus);
        PressConsole("Load");
        StringAssert.Contains("Ward", consoleRecords.Status);
        StringAssert.Contains("Best: 2 dodges", consoleRecords.Status);
        Assert.AreEqual("Saved trophies and best reloaded", consoleRecords.StorageStatus);
        Assert.IsTrue(consoleArena.transform.Find("Practice trophy shelf/Ward trophy").gameObject.activeSelf);
    }

    IEnumerator OpenConsoleRoom()
    {
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
            new LoadSceneParameters(LoadSceneMode.Additive));
        scene = SceneManager.GetSceneByPath(ScenePath);
        consoleArena = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            consoleArena = root.GetComponentInChildren<PracticeArena>();
            if (consoleArena != null) break;
        }
        Assert.IsNotNull(consoleArena);
        float deadline = Time.realtimeSinceStartup + 8f;
        while (consoleArena.GetComponent<PracticeRecords>() == null && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.IsNotNull(consoleArena.GetComponent<PracticeRecords>(), "practice room did not initialize");
        Assert.IsNull(consoleArena.GetComponent<PracticeConsole>(), "run smoke test without an active XR display");

        Object.Destroy(consoleArena.GetComponent<PracticeRecords>());
        yield return null;
        consoleRecords = consoleArena.gameObject.AddComponent<PracticeRecords>();
        consoleRecords.Initialize(consoleArena.transform, testRecordKey);
        typeof(PracticeArena).GetField("records", PrivateInstance).SetValue(consoleArena, consoleRecords);

        consoleArena.SendMessage("UseReset");
        typeof(PracticeArena).GetMethod("CreatePracticeConsole", PrivateInstance)
            .Invoke(consoleArena, new object[] { consoleArena.view.transform.parent, true });
        WalkToConsole();
    }

    static readonly System.Reflection.BindingFlags PrivateInstance =
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

    T ArenaField<T>(string name) =>
        (T)typeof(PracticeArena).GetField(name, PrivateInstance).GetValue(consoleArena);

    void WalkToConsole()
    {
        consoleArena.rig.position = new Vector3(1.65f, 0, -3f);
        consoleArena.GetComponent<PracticeConsole>().Tick(true, true);
    }

    void PressConsole(string title)
    {
        var button = consoleArena.transform.Find($"Practice console/Angled controls/{title} poke button");
        Assert.IsNotNull(button, title);
        var interactable = button.GetComponent("XRSimpleInteractable");
        Assert.IsNotNull(interactable, title);
        var callback = interactable.GetType().GetProperty("selectEntered").GetValue(interactable);
        callback.GetType().GetMethod("Invoke").Invoke(callback, new object[] { null });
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
