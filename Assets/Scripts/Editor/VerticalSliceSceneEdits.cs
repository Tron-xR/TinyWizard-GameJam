using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Deterministically reapplies the v0.6.0 gameplay scene edits to TinyWizard.unity.
///
/// The working scene was reserialized to binary by Unity, so it had to be restored
/// from HEAD. This utility re-applies the five edits that were made by hand before
/// the restore, resolving every reference by role in the hierarchy rather than by
/// hard-coded fileID, so no fileIDs are invented and the result is stable.
///
/// Modes (all callable headless via -executeMethod):
///   VerticalSliceSceneEdits.Dump     - report the current state, change nothing
///   VerticalSliceSceneEdits.Reapply  - apply the five edits and save
///   VerticalSliceSceneEdits.Validate - assert the edits are in place
/// </summary>
public static class VerticalSliceSceneEdits
{
    private const string ScenePath = "Assets/Scenes/TinyWizard.unity";

    private const string PlayerName = "Player";
    private const string ModelName = "Model Cube";
    private const string CameraTargetName = "CameraTarget";
    private const string CameraPivotName = "CameraPivot";
    private const string ManaUIName = "ManaUI";
    private const string SpellIconName = "SpellIcon";
    private const string SpellNameTextName = "SpellNameText";

    private static int _fail;

    [MenuItem("Tiny Wizard/Reapply Scene Edits", priority = 41)]
    public static void Reapply()
    {
        _fail = 0;

        // Unity resets this back to Mixed on exit, so it must be forced on every
        // run or the text scene is silently rewritten as binary.
        EditorSettings.serializationMode = SerializationMode.ForceText;
        Debug.Log($"[SceneEdits] serialization mode = {EditorSettings.serializationMode}");

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Debug.Log($"[SceneEdits] opened '{scene.path}' (valid={scene.IsValid()}).");
        if (!scene.IsValid())
        {
            Debug.LogError("[SceneEdits] scene failed to open; nothing applied.");
            return;
        }

        // 1. Mana is a real resource: casting must consume it.
        SpellManager spellManager = Object.FindFirstObjectByType<SpellManager>();
        if (spellManager == null)
        {
            Debug.LogError("[SceneEdits] no SpellManager in scene.");
            _fail++;
        }
        else
        {
            SetBool(spellManager, "useMana", true);
            Debug.Log("[SceneEdits] SpellManager.useMana = 1");
        }

        // 2 + 3. Player animator and camera follow references, resolved by role.
        GameObject player = FindDeep(PlayerName);
        if (player == null)
        {
            Debug.LogError("[SceneEdits] no Player in scene.");
            _fail++;
        }
        else
        {
            PlayerController pc = player.GetComponent<PlayerController>();
            if (pc == null)
            {
                Debug.LogError("[SceneEdits] Player has no PlayerController.");
                _fail++;
            }
            else
            {
                Animator animator = player.GetComponentInChildren<Animator>(true);
                if (animator != null)
                {
                    SetObject(pc, "animator", animator);
                    Debug.Log($"[SceneEdits] PlayerController.animator -> '{animator.name}'");
                }
                else
                {
                    Debug.LogError("[SceneEdits] no Animator under Player.");
                    _fail++;
                }

                // PlayerController.cameraTransform is the movement BASIS, so it must be
                // the CameraPivot: it carries yaw only, and a pitched camera would make
                // the player walk into the floor when looking down. CameraTarget is
                // what the camera follows, not what the player steers by.
                GameObject camGO = FindDeep(CameraPivotName) ?? FindDeep(CameraTargetName);
                if (camGO != null)
                {
                    SetObject(pc, "cameraTransform", camGO.transform);
                    Debug.Log($"[SceneEdits] PlayerController.cameraTransform -> '{camGO.name}'");
                }
                else
                {
                    Debug.LogError($"[SceneEdits] neither '{CameraPivotName}' nor '{CameraTargetName}' in scene. " +
                                   "Run 'Tiny Wizard/Build Vertical Slice/5 - Rebuild Player Controls + Camera'.");
                    _fail++;
                }

                // The controller reads intent from the router; without this the player
                // cannot move at all.
                PlayerInputRouter router = player.GetComponent<PlayerInputRouter>();
                if (router != null) SetObject(pc, "input", router);
                else
                {
                    Debug.LogError("[SceneEdits] Player has no PlayerInputRouter. " +
                                   "Run 'Tiny Wizard/Build Vertical Slice/5 - Rebuild Player Controls + Camera'.");
                    _fail++;
                }
            }
        }

        // 4 + 5. ManaUI spell icon and spell name readout.
        EnsureManaUi();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[SceneEdits] saved '{ScenePath}' (mode={EditorSettings.serializationMode}).");

        Validate();
    }

    [MenuItem("Tiny Wizard/Dump Scene Edits", priority = 42)]
    public static void Dump()
    {
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Debug.Log($"[SceneEdits] DUMP of '{scene.path}'");

        SpellManager sm = Object.FindFirstObjectByType<SpellManager>();
        Debug.Log($"[SceneEdits]   useMana = {GetBool(sm, "useMana")}");

        PlayerController pc = Object.FindFirstObjectByType<PlayerController>();
        Debug.Log($"[SceneEdits]   animator = {Name(GetObject(pc, "animator"))}");
        Debug.Log($"[SceneEdits]   cameraTransform = {Name(GetObject(pc, "cameraTransform"))}");

        ManaUI manaUI = Object.FindFirstObjectByType<ManaUI>();
        Debug.Log($"[SceneEdits]   ManaUI count = {Object.FindObjectsByType<ManaUI>(FindObjectsSortMode.None).Length}");
        Debug.Log($"[SceneEdits]   spellIcon = {Name(GetObject(manaUI, "spellIcon"))}");
        Debug.Log($"[SceneEdits]   spellNameText = {Name(GetObject(manaUI, "spellNameText"))}");

        // Enumerate every ManaUI so a duplicate can be resolved on evidence rather
        // than by guessing which one is the incomplete copy.
        ManaUI[] all = Object.FindObjectsByType<ManaUI>(FindObjectsSortMode.None);
        Debug.Log($"[SceneEdits]   --- {all.Length} ManaUI object(s) ---");
        foreach (ManaUI m in all)
        {
            Transform t = m.transform;
            string children = string.Join(", ", System.Array.ConvertAll(
                t.GetComponentsInChildren<Transform>(true), x => x.name));
            Debug.Log($"[SceneEdits]   ManaUI path='{Path(t)}' children=[{children}]");
            foreach (string field in new[] { "manaFill", "manaText", "spellIcon", "spellNameText" })
                Debug.Log($"[SceneEdits]       {field} = {Name(GetObject(m, field))}");
        }
    }

    private static string Path(Transform t)
    {
        string p = t.name;
        while (t.parent != null) { t = t.parent; p = t.name + "/" + p; }
        return p;
    }

    [MenuItem("Tiny Wizard/Validate Scene Edits", priority = 43)]
    public static void Validate()
    {
        _fail = 0;
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        SpellManager sm = Object.FindFirstObjectByType<SpellManager>();
        Expect(sm != null, "SpellManager present");
        Expect(GetBool(sm, "useMana"), "SpellManager.useMana == 1");

        PlayerController pc = Object.FindFirstObjectByType<PlayerController>();
        Expect(GetObject(pc, "animator") is Animator, "PlayerController.animator assigned");
        Expect(GetObject(pc, "cameraTransform") is Transform, "PlayerController.cameraTransform assigned");

        ManaUI manaUI = Object.FindFirstObjectByType<ManaUI>();
        Expect(manaUI != null, "ManaUI present");
        Expect(Object.FindObjectsByType<ManaUI>(FindObjectsSortMode.None).Length == 1, "exactly one ManaUI");
        Expect(GetObject(manaUI, "spellIcon") is Image, "ManaUI.spellIcon assigned");
        Expect(GetObject(manaUI, "spellNameText") is Text, "ManaUI.spellNameText assigned");

        Debug.Log($"[SceneEdits] VALIDATION {(Application.isBatchMode ? (_fail == 0 ? "PASSED" : "FAILED") : "complete")} (failures: {_fail})");
    }

    // -----------------------------------------------------------------
    // ManaUI children
    // -----------------------------------------------------------------

    private static void EnsureManaUi()
    {
        ManaUI[] all = Object.FindObjectsByType<ManaUI>(FindObjectsSortMode.None);
        if (all.Length == 0)
        {
            Debug.LogError("[SceneEdits] no ManaUI to wire.");
            _fail++;
            return;
        }

        ManaUI manaUI = ResolveDuplicateManaUi(all);
        Transform root = manaUI.transform;

        // Icon: a blank Image is expected until real spell art exists.
        Transform icon = FindChildDeep(root, SpellIconName);
        if (icon == null)
        {
            GameObject go = new GameObject(SpellIconName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(root, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(12f, 12f);
            rt.sizeDelta = new Vector2(48f, 48f);
            go.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.15f);
            icon = go.transform;
            Debug.Log($"[SceneEdits] created ManaUI/{SpellIconName}");
        }
        SetObject(manaUI, "spellIcon", icon.GetComponent<Image>());

        // Spell name readout. LegacyRuntime.ttf is the Unity 6 built-in font;
        // CONTRIBUTING.md forbids reintroducing the Arial.ttf lookup.
        Transform label = FindChildDeep(root, SpellNameTextName);
        if (label == null)
        {
            GameObject go = new GameObject(SpellNameTextName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.transform.SetParent(root, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(12f, -12f);
            rt.sizeDelta = new Vector2(260f, 28f);

            Text text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (text.font == null)
                Debug.LogWarning("[SceneEdits] LegacyRuntime.ttf not found; label will use no font.");
            text.fontSize = 18;
            text.alignment = TextAnchor.MiddleLeft;
            text.color = Color.white;
            text.text = "Attack";
            label = go.transform;
            Debug.Log($"[SceneEdits] created ManaUI/{SpellNameTextName}");
        }
        SetObject(manaUI, "spellNameText", label.GetComponent<Text>());
    }

    // -----------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------

    /// <summary>Finds a GameObject by name anywhere in the scene, including inactive.</summary>
    private static GameObject FindDeep(string name)
    {
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t.gameObject;
        return null;
    }

    private static Transform FindChildDeep(Transform parent, string name)
    {
        foreach (Transform t in parent.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    /// <summary>
    /// The scene historically contained two sibling "Canvas/ManaUI" objects. The
    /// incomplete one had a null manaText, so the copy with the most wired
    /// references is kept and the rest are removed. Decided on evidence rather
    /// than on sibling order, which is not stable.
    /// </summary>
    private static ManaUI ResolveDuplicateManaUi(ManaUI[] all)
    {
        ManaUI best = all[0];
        int bestScore = ScoreManaUi(best);
        for (int i = 1; i < all.Length; i++)
        {
            int score = ScoreManaUi(all[i]);
            if (score > bestScore)
            {
                bestScore = score;
                best = all[i];
            }
        }

        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == best) continue;
            Debug.Log($"[SceneEdits] removing duplicate ManaUI '{Path(all[i].transform)}' " +
                      $"(score {ScoreManaUi(all[i])} vs kept {bestScore})");
            Object.DestroyImmediate(all[i].gameObject);
        }

        Debug.Log($"[SceneEdits] kept ManaUI '{Path(best.transform)}' (score {bestScore})");
        return best;
    }

    private static int ScoreManaUi(ManaUI m)
    {
        int score = 0;
        foreach (string field in new[] { "manaFill", "manaText", "spellIcon", "spellNameText" })
            if (GetObject(m, field) != null) score++;
        return score;
    }

    private static void SetBool(Object target, string field, bool value)
    {
        SerializedObject so = new SerializedObject(target);
        so.FindProperty(field).boolValue = value;
        so.ApplyModifiedProperties();
    }

    private static void SetObject(Object target, string field, Object value)
    {
        SerializedObject so = new SerializedObject(target);
        so.FindProperty(field).objectReferenceValue = value;
        so.ApplyModifiedProperties();
    }

    private static bool GetBool(Object target, string field)
    {
        if (target == null) return false;
        SerializedObject so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        return p != null && p.boolValue;
    }

    private static Object GetObject(Object target, string field)
    {
        if (target == null) return null;
        SerializedObject so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        return p == null ? null : p.objectReferenceValue;
    }

    private static string Name(Object o) => o == null ? "NULL" : o.name;

    private static void Expect(bool ok, string label)
    {
        if (ok) Debug.Log($"[SceneEdits]   PASS  {label}");
        else
        {
            _fail++;
            Debug.LogError($"[SceneEdits]   FAIL  {label}");
        }
    }
}
