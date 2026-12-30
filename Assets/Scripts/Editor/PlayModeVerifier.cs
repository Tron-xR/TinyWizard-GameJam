using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Drives RuntimeVerificationHarness in a real Play Mode session.
///
/// The harness runs against a temporary copy of the gameplay scene so
/// TinyWizard.unity is never modified by verification. Results are written by the
/// runtime harness to a file, because static state does not survive the domain
/// reloads that entering/leaving Play Mode performs.
///
/// Usage (headless):
///   Unity -batchmode -nographics -projectPath . \
///         -executeMethod PlayModeVerifier.Run -logFile harness.log
/// Exit code 0 = all checks passed, 1 = at least one failure, 2 = harness error.
/// </summary>
public static class PlayModeVerifier
{
    private const string GameplayScenePath = "Assets/Scenes/TinyWizard.unity";
    private const string TempScenePath = "Assets/Scenes/__RuntimeVerification.unity";
    private const string PrefabFolder = "Assets/Prefabs/Enemies/";

    private static readonly string ResultFile = Path.GetFullPath(
        Path.Combine(Path.GetDirectoryName(Application.dataPath), "RuntimeVerificationResults.txt"));

    // Entering Play Mode reloads the script domain, which clears static fields and
    // event subscriptions. The run state therefore lives in SessionState (which
    // survives domain reloads) and the update hook is re-registered by an
    // InitializeOnLoad callback on the far side of the reload.
    private const string ActiveKey = "PlayModeVerifier.Active";
    private const string DeadlineKey = "PlayModeVerifier.Deadline";

    /// <summary>
    /// Hard stop for the whole run. Deliberately longer than the harness watchdog
    /// so the harness reports its own failure first; this is only the backstop that
    /// stops the editor if Play Mode itself dies.
    /// </summary>
    private const double TimeoutSeconds = 1200d;

    public static void Run() => Run(GameplayScenePath, AddHarness);

    /// <summary>Plays Level1 from start to finish. Same exit codes as <see cref="Run()"/>.</summary>
    public static void RunLevel1() => Run(Level1Builder.ScenePath, host => host.AddComponent<Level1Verification>());

    private static void Run(string scenePath, System.Action<GameObject> addHarness)
    {
        ClearResults();
        if (!BuildTempScene(scenePath, addHarness))
        {
            Finish(2, "Failed to build the temporary verification scene.");
            return;
        }

        SessionState.SetBool(ActiveKey, true);
        SessionState.SetString(DeadlineKey,
            (EditorApplication.timeSinceStartup + TimeoutSeconds).ToString("R",
                System.Globalization.CultureInfo.InvariantCulture));
        EnterPlay();
    }

    /// <summary>Re-attaches the update pump after the Play Mode domain reload.</summary>
    [InitializeOnLoadMethod]
    private static void ReattachAfterReload()
    {
        if (!SessionState.GetBool(ActiveKey, false)) return;
        EditorApplication.update -= Pump;
        EditorApplication.update += Pump;
        Debug.Log("[PlayModeVerifier] pump reattached after domain reload");
    }

    private static bool ResultsComplete()
    {
        if (!File.Exists(ResultFile)) return false;
        try
        {
            return File.ReadAllLines(ResultFile).Contains("COMPLETE");
        }
        catch (IOException) { return false; }
    }

    private static double Deadline()
    {
        string raw = SessionState.GetString(DeadlineKey, "0");
        return double.TryParse(raw, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double d) ? d : 0d;
    }

    private static void EnterPlay()
    {
        if (!EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode)
            EditorApplication.EnterPlaymode();
    }

    /// <summary>Called every editor tick while we wait for the run to finish.</summary>
    private static void Pump()
    {
        if (!SessionState.GetBool(ActiveKey, false)) return;

        // Results are flushed after every group, so the file existing is not enough:
        // wait for the COMPLETE marker the harness writes when it has finished.
        bool haveResults = ResultsComplete();
        bool timedOut = EditorApplication.timeSinceStartup > Deadline();

        if (haveResults)
        {
            // Results are in, but Play Mode is still running. Exit it first: the
            // editor must not be terminated from inside a Play Mode callback, and
            // the temporary scene must be cleaned up from edit mode.
            if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
                return;
            }

            EditorApplication.update -= Pump;
            SessionState.SetBool(ActiveKey, false);
            Report(true);
            return;
        }

        if (timedOut)
        {
            Debug.LogError("[PlayModeVerifier] Timed out waiting for harness results.");
            if (EditorApplication.isPlaying)
            {
                SessionState.SetBool(ActiveKey, true); // stay armed for the next tick
                EditorApplication.ExitPlaymode();
                return;
            }

            EditorApplication.update -= Pump;
            SessionState.SetBool(ActiveKey, false);
            Report(false);
        }
    }

    private static bool BuildTempScene(string scenePath, System.Action<GameObject> addHarness)
    {
        if (!File.Exists(scenePath))
        {
            Debug.LogError($"[PlayModeVerifier] Missing gameplay scene {scenePath}");
            return false;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;

        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        if (!scene.IsValid())
        {
            Debug.LogError("[PlayModeVerifier] Could not open the gameplay scene.");
            return false;
        }

        // Work on a copy: the harness must not pollute the committed scene.
        if (File.Exists(TempScenePath)) AssetDatabase.DeleteAsset(TempScenePath);
        if (!EditorSceneManager.SaveScene(scene, TempScenePath))
        {
            Debug.LogError("[PlayModeVerifier] Could not write the temporary verification scene.");
            return false;
        }

        addHarness(new GameObject("__RuntimeVerificationHarness"));

        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
        {
            Debug.LogError("[PlayModeVerifier] Could not save the harness into the temporary scene.");
            return false;
        }

        Debug.Log($"[PlayModeVerifier] temp scene ready with harness; result file -> {ResultFile}");
        return true;
    }

    private static void AddHarness(GameObject host)
    {
        var so = new SerializedObject(host.AddComponent<RuntimeVerificationHarness>());
        so.FindProperty("cockroachPrefab").objectReferenceValue = Load("Cockroach");
        so.FindProperty("spiderPrefab").objectReferenceValue = Load("Spider");
        so.FindProperty("flyPrefab").objectReferenceValue = Load("Fly");
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static GameObject Load(string prefabName)
    {
        string path = PrefabFolder + prefabName + ".prefab";
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (go == null) Debug.LogError($"[PlayModeVerifier] Missing prefab {path}");
        return go;
    }

    private static void Report(bool haveResults)
    {
        var pass = new List<string>();
        var fail = new List<string>();

        // Read the results before clearing anything: ClearResults deletes this file.
        if (haveResults)
        {
            foreach (string line in File.ReadAllLines(ResultFile))
            {
                if (line.StartsWith("SUMMARY")) continue;
                if (line.StartsWith("COMPLETE")) continue;
                if (line.StartsWith("PASS")) pass.Add(line);
                else if (line.StartsWith("FAIL")) fail.Add(line);
            }
        }

        // Clean up the temporary scene so it never reaches the build.
        if (File.Exists(TempScenePath)) AssetDatabase.DeleteAsset(TempScenePath);
        ClearResults();

        if (!haveResults)
        {
            Finish(2, "Harness produced no results file (see earlier errors).");
            return;
        }

        Debug.Log("===== RUNTIME VERIFICATION =====");
        foreach (string f in fail) Debug.Log("[RTVERIFY] " + f);
        Debug.Log($"===== PASS: {pass.Count}  FAIL: {fail.Count} =====");

        Finish(fail.Count == 0 ? 0 : 1, null);
    }

    private static void ClearResults()
    {
        if (File.Exists(ResultFile))
        {
            try { File.Delete(ResultFile); } catch (IOException) { /* retried next run */ }
        }
    }

    private static void Finish(int code, string message)
    {
        if (!string.IsNullOrEmpty(message)) Debug.LogError($"[PlayModeVerifier] {message}");
        Debug.Log($"[PlayModeVerifier] exiting with code {code}");
        EditorApplication.Exit(code);
    }
}
