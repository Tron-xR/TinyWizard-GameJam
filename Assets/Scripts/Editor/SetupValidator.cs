using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

public class SetupValidator : EditorWindow
{
    private static readonly HashSet<string> IgnoredProperties = new HashSet<string>
    {
        "m_Script", "m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset",
        "m_GameObject", "m_CorrespondingSourceAsset", "m_EditorClassIdentifier", "m_AssetGUID",
        "m_ScriptingDefineSymbols", "m_ParentPrefab", "m_SourcePrefab"
    };

    /// <summary>
    /// Optional references that are legitimately empty until final art/audio lands.
    /// Tracked in RESOURCES.md, so they are hidden unless the toggle is on.
    /// </summary>
    private static readonly HashSet<string> OptionalProperties = new HashSet<string>
    {
        // Audio
        "detectionSound", "attackSound", "hitSound", "deathSound", "footstepSound",
        "idleLoopSound", "chaseLoopSound", "pickupSFX", "defaultSounds", "surfaceSounds",
        // VFX
        "hitVFXPrefab", "deathVFXPrefab", "attackVFXPrefab", "detectionVFXPrefab",
        "pickupVFXPrefab", "spellProjectilePrefab", "webProjectilePrefab",
        // Optional art
        "spellIcon", "manaBarSprite", "healthBarSprite",
    };

    private readonly List<string> _results = new List<string>();
    private Vector2 _scroll;
    private bool _showOptional = false;

    [MenuItem("Tiny Wizard/Validate Project Setup")]
    public static void Open()
    {
        var w = GetWindow<SetupValidator>("Setup Validator");
        w.minSize = new Vector2(560, 400);
        w.Show();
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("Tiny Wizard - Setup Validation", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Read-only audit of serialized references plus a NavMesh rebake button. Does not restructure the scene.",
            MessageType.Info);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Run Validation", GUILayout.Height(30)))
                RunValidation();
            if (GUILayout.Button("Rebake NavMesh Surfaces", GUILayout.Height(30)))
                RebakeNavMesh();
        }

        EditorGUILayout.Space();
        _showOptional = EditorGUILayout.ToggleLeft(
            "Show optional (pending asset) references", _showOptional);
        EditorGUILayout.LabelField($"Results: {_results.Count}", EditorStyles.miniBoldLabel);

        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        if (_results.Count == 0)
            EditorGUILayout.HelpBox("No results yet. Press Run Validation.", MessageType.Info);

        foreach (var r in _results)
        {
            var t = r.StartsWith("[ERR]") ? MessageType.Error
                  : r.StartsWith("[WARN]") ? MessageType.Warning
                  : MessageType.Info;
            EditorGUILayout.HelpBox(r, t);
        }
        EditorGUILayout.EndScrollView();
    }

    private void RunValidation()
    {
        _results.Clear();

        if (!NavMesh.SamplePosition(Vector3.zero, out _, 3f, NavMesh.AllAreas))
            Add("WARN", "No NavMesh under the world origin. Enemies cannot path. Press Rebake NavMesh Surfaces.");

        foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            AuditObject(go);

        AuditSpawners();
        AuditPlayer();
        AuditDuplicates();
        Add("INFO", "---- validation finished ----");
    }

    private void AuditObject(GameObject go)
    {
        foreach (var comp in go.GetComponents<Component>())
        {
            if (comp == null)
            {
                Add("ERR", $"Missing (deleted) script on '{Path(go)}'.");
                continue;
            }

            var so = new SerializedObject(comp);
            var it = so.GetIterator();
            bool enterChildren = true;
            while (it.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                if (it.objectReferenceValue != null) continue;
                if (IgnoredProperties.Contains(it.name)) continue;
                if (it.name.StartsWith("m_")) continue;
                if (!_showOptional && OptionalProperties.Contains(it.name)) continue;

                Add("WARN", $"Unassigned '{it.displayName}' on {comp.GetType().Name} ({Path(go)}).");
            }
        }

        foreach (Transform t in go.transform)
            AuditObject(t.gameObject);
    }

    private void AuditSpawners()
    {
        var spawners = Object.FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None);
        if (spawners.Length == 0)
        {
            Add("ERR", "No EnemySpawner in the scene.");
            return;
        }

        foreach (var s in spawners)
        {
            var so = new SerializedObject(s);
            var prefabs = so.FindProperty("enemyPrefabs");
            var points = so.FindProperty("spawnPoints");

            if (prefabs.arraySize == 0)
                Add("ERR", $"EnemySpawner '{Path(s.gameObject)}' has no enemyPrefabs - nothing will spawn.");
            else
                Add("OK", $"EnemySpawner has {prefabs.arraySize} enemy prefab(s).");

            if (points.arraySize == 0)
                Add("ERR", $"EnemySpawner '{Path(s.gameObject)}' has no spawnPoints.");

            for (int i = 0; i < prefabs.arraySize; i++)
            {
                var p = prefabs.GetArrayElementAtIndex(i).objectReferenceValue as GameObject;
                if (p == null) continue;

                if (p.GetComponent<EnemyBase>() == null)
                    Add("ERR", $"Enemy prefab '{p.name}' is missing EnemyBase.");
                if (p.GetComponent<NavMeshAgent>() == null)
                    Add("ERR", $"Enemy prefab '{p.name}' is missing NavMeshAgent.");
                if (p.GetComponent<EnemyStateMachine>() == null)
                    Add("ERR", $"Enemy prefab '{p.name}' is missing EnemyStateMachine.");
                if (p.GetComponent<EnemyHealth>() == null)
                    Add("ERR", $"Enemy prefab '{p.name}' is missing EnemyHealth.");
                if (p.GetComponent<Collider>() == null)
                    Add("ERR", $"Enemy prefab '{p.name}' is missing a Collider.");
            }

            for (int i = 0; i < points.arraySize; i++)
            {
                if (points.GetArrayElementAtIndex(i).objectReferenceValue == null)
                    Add("WARN", $"EnemySpawner '{Path(s.gameObject)}' spawnPoint {i} is an empty slot.");
            }
        }
    }

    private void AuditPlayer()
    {
        var p = Object.FindFirstObjectByType<PlayerController>();
        if (p == null)
        {
            Add("ERR", "No PlayerController in the scene.");
            return;
        }

        if (p.GetComponent<PlayerHealth>() == null) Add("ERR", "Player is missing PlayerHealth.");
        if (p.GetComponent<SpellManager>() == null) Add("ERR", "Player is missing SpellManager.");
        if (p.GetComponent<PlayerInputRouter>() == null) Add("ERR", "Player is missing PlayerInputRouter.");
        if (p.GetComponentInChildren<Animator>() == null) Add("WARN", "Player has no Animator in its hierarchy.");
        if (p.GetComponent<FootstepAudio>() == null) Add("WARN", "Player is missing FootstepAudio.");

        var sm = p.GetComponent<SpellManager>();
        if (sm == null) return;

        var spells = new SerializedObject(sm).FindProperty("spells");
        if (spells.arraySize == 0)
            Add("ERR", "SpellManager.spells is empty - no spell can be cast.");
        else
            Add("OK", $"SpellManager has {spells.arraySize} spell(s).");
    }

    private void AuditDuplicates()
    {
        var managers = Object.FindObjectsByType<ManaUI>(FindObjectsSortMode.None);
        if (managers.Length == 0) Add("WARN", "No ManaUI in the scene.");
        else if (managers.Length > 1) Add("ERR", $"Found {managers.Length} ManaUI objects - expected 1.");

        var pause = Object.FindObjectsByType<PauseManager>(FindObjectsSortMode.None);
        if (pause.Length == 0) Add("WARN", "No PauseManager in the scene.");
        else if (pause.Length > 1) Add("ERR", $"Found {pause.Length} PauseManager objects - expected 1.");

        foreach (var pm in pause)
        {
            if (pm.pauseCanvas == null) Add("ERR", "PauseManager.pauseCanvas is unassigned.");
        }
    }

    private void RebakeNavMesh()
    {
        var surfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None);
        if (surfaces.Length == 0)
        {
            Add("ERR", "No NavMeshSurface in the scene.");
            return;
        }

        foreach (var s in surfaces)
        {
            // BuildNavMesh writes into the component, so it must be marked dirty
            // or the new data is lost the next time the scene is saved.
            Undo.RecordObject(s, "Rebake NavMesh");
            s.BuildNavMesh();
            EditorUtility.SetDirty(s);
            Add("OK", $"Rebaked NavMeshSurface on '{Path(s.gameObject)}'.");
        }

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
            UnityEngine.SceneManagement.SceneManager.GetActiveScene());

        Add("INFO", "NavMesh rebake finished. Save the scene (Ctrl+S) to keep the data.");
    }

    private static string Path(GameObject go)
    {
        var stack = new Stack<string>();
        for (Transform t = go.transform; t != null; t = t.parent) stack.Push(t.name);
        return string.Join("/", stack);
    }

    private void Add(string level, string message)
    {
        var line = $"[{level}] {message}";
        _results.Add(line);
        if (level == "ERR") Debug.LogError($"[TinyWizardValidator] {line}");
        else if (level == "WARN") Debug.LogWarning($"[TinyWizardValidator] {line}");
        else Debug.Log($"[TinyWizardValidator] {line}");
    }
}
