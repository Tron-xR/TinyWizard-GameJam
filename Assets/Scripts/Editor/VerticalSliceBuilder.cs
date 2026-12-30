using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Builds the v0.6.0 playable vertical slice from scripts that already exist:
/// enemy prefabs, the kitchen encounter (spawn points, traversal obstacle,
/// collectibles, level goal), the enemy spawner, the win canvas, the main menu
/// scene, and the NavMesh bake.
///
/// Every step is idempotent - re-running replaces what it created instead of
/// duplicating it, so it is safe to run after partial setup or scene edits.
///
/// Placeholder visuals are primitives on purpose. No final enemy art, audio or
/// VFX assets exist yet; see RESOURCES.md for the outstanding list.
/// </summary>
public static class VerticalSliceBuilder
{
    private const string GameplaySceneName = "TinyWizard";
    private const string MainMenuSceneName = "MainMenu";

    private const string EnemyPrefabFolder = "Assets/Prefabs/Enemies";
    private const string MaterialFolder = "Assets/Materials/Generated";
    private const string ScenesFolder = "Assets/Scenes";
    private const string GameplayScenePath = "Assets/Scenes/TinyWizard.unity";

    // Must match ProjectSettings/NavMeshAreas.asset (TinyAgent).
    private const int TinyAgentTypeId = -334000983;
    private const float TinyAgentRadius = 0.15f;
    private const float TinyAgentHeight = 0.3f;

    private const string EncounterRootName = "Encounter";
    private const string WinCanvasName = "WinCanvas";
    private const string StrayEnemyName = "CockroachEnemy";
    private const string EventSystemName = "EventSystem";
    private const string CameraRigName = "Main Camera Rig";
    private const string CameraPivotName = "CameraPivot";
    private const string CameraTargetName = "CameraTarget";
    private const string CastOriginName = "CastOrigin";
    private const float DefaultCameraDistance = 4f;

    // The project-wide default actions asset. It already carries a full "UI" map
    // (Point/Click/Navigate/Submit/Cancel/ScrollWheel), which is what an
    // InputSystemUIInputModule needs. Assigning this persistent project asset -
    // rather than InputSystemUIInputModule.AssignDefaultActions(), which builds an
    // in-memory DefaultInputActions - is what makes the wiring survive a save.
    private const string DefaultActionsPath = "Assets/InputSystem_Actions.inputactions";

    // Open kitchen floor in TinyWizard.unity spans roughly x -24..24, z -8..24.
    // The counters occupy z -1..5, so the encounter lives on the open floor behind them.
    private static readonly Vector3 PlayerStart = new Vector3(0f, 0.6f, 18f);
    private static readonly Vector3 StepPosition = new Vector3(0f, 0.4f, 8.5f);
    private static readonly Vector3[] SpawnPointPositions =
    {
        new Vector3(-7f, 0.1f, 15f),
        new Vector3(0f, 0.1f, 14f),
        new Vector3(7f, 0.1f, 15f),
        new Vector3(-4f, 0.1f, 10f),
        new Vector3(4f, 0.1f, 10f),
    };

    private static readonly Dictionary<Object, SerializedObject> SerializedCache = new Dictionary<Object, SerializedObject>();

    // ==================================================================
    // MENU ENTRIES
    // ==================================================================

    [MenuItem("Tiny Wizard/Build Vertical Slice/Build Everything", priority = 20)]
    public static void BuildEverything()
    {
        // Generated scenes and prefabs must stay text-serialised. Binary output is
        // unreviewable in version control and breaks the direct-YAML editing
        // workflow this project relies on, so the mode is enforced before saving.
        Debug.Log($"[VerticalSliceBuilder] Serialization mode was {EditorSettings.serializationMode}.");
        EditorSettings.serializationMode = SerializationMode.ForceText;
        Debug.Log($"[VerticalSliceBuilder] Serialization mode set to {EditorSettings.serializationMode}.");

        // The encounter and NavMesh steps operate on the open scene, so the gameplay
        // scene must be active first. Relying on prior editor state made the whole
        // pipeline silently skip those steps during headless (-executeMethod) runs.
        if (!EnsureGameplaySceneOpen())
        {
            Notify("Cannot Build",
                $"Assets/Scenes/{GameplaySceneName}.unity could not be opened. Nothing was built.");
            return;
        }

        BuildEnemyPrefabs();
        string[] paths = EnemyPrefabPaths();

        BuildEncounter(paths);
        BakeNavMesh();
        SaveActiveScene();

        CreateMainMenuScene();
        AddScenesToBuildSettings();

        // Reopens the gameplay scene internally, so it runs last and repairs the
        // camera wiring there plus the EventSystem in both scenes.
        FixUiInput();
        RebuildPlayerControlsAndCamera();
        BuildHudAndPauseMenu();
        BuildPlayerVisual();
        BuildFeedback();
        ReopenGameplayScene();

        Notify(
            "Vertical Slice Built",
            "Enemy prefabs:\n  Cockroach, Spider, Fly\n\n" +
            "Encounter:\n  Player start, traversal step, 5 spawn points,\n" +
            "  health + mana orbs, level goal, EnemySpawner, WinCanvas\n\n" +
            "Main menu:\n  Assets/Scenes/MainMenu.unity\n\n" +
            "UI input:\n  exactly one EventSystem per scene\n\n" +
            "Player controls + camera:\n  PlayerInputRouter, camera rig, all references assigned\n\n" +
            $"NavMesh baked. {GameplaySceneName}.unity is open - press Play to test.");
    }

    /// <summary>
    /// Shows a completion dialog, or logs it when running headless (-batchmode).
    /// EditorUtility.DisplayDialog is suppressed in batch mode, so this keeps the
    /// same information visible in the log for CI-style verification runs.
    /// </summary>
    private static void Notify(string title, string message)
    {
        if (Application.isBatchMode)
            Debug.Log($"[VerticalSliceBuilder] {title}\n{message}");
        else
            EditorUtility.DisplayDialog(title, message, "OK");
    }

    [MenuItem("Tiny Wizard/Build Vertical Slice/1 - Build Enemy Prefabs", priority = 21)]
    public static void BuildEnemyPrefabsMenu() => BuildEnemyPrefabs();

    [MenuItem("Tiny Wizard/Build Vertical Slice/2 - Build Encounter", priority = 22)]
    public static void BuildEncounterMenu()
    {
        string[] existing = EnemyPrefabPaths();
        if (existing.Length == 0)
        {
            Notify("Missing Enemy Prefabs", "Run '1 - Build Enemy Prefabs' first.");
            return;
        }

        if (!EnsureGameplaySceneOpen())
        {
            Notify("Cannot Build Encounter",
                $"Assets/Scenes/{GameplaySceneName}.unity could not be opened. Nothing was written.");
            return;
        }

        BuildEncounter(existing);
        BakeNavMesh();
        SaveActiveScene();
    }

    [MenuItem("Tiny Wizard/Build Vertical Slice/3 - Create Main Menu Scene", priority = 23)]
    public static void CreateMainMenuSceneMenu() => CreateMainMenuScene();

    [MenuItem("Tiny Wizard/Build Vertical Slice/Bake NavMesh", priority = 24)]
    public static void BakeNavMeshMenu()
    {
        if (!EnsureGameplaySceneOpen())
        {
            Notify("Cannot Bake",
                $"Assets/Scenes/{GameplaySceneName}.unity could not be opened. NavMesh not baked.");
            return;
        }

        BakeNavMesh();
        SaveActiveScene();
    }

    [MenuItem("Tiny Wizard/Build Vertical Slice/4 - Fix UI Input", priority = 25)]
    public static void FixUiInputMenu()
    {
        if (!FixUiInput())
        {
            Notify("Cannot Fix UI Input",
                $"Assets/Scenes/{GameplaySceneName}.unity could not be opened. Nothing was written.");
            return;
        }

        Notify("UI Input Fixed",
            "Added/verified exactly one EventSystem with an InputSystemUIInputModule in\n" +
            $"  Assets/Scenes/{GameplaySceneName}.unity\n" +
            $"  Assets/Scenes/{MainMenuSceneName}.unity");
    }

    [MenuItem("Tiny Wizard/Build Vertical Slice/5 - Rebuild Player Controls + Camera", priority = 26)]
    public static void RebuildPlayerControlsAndCameraMenu()
    {
        if (!RebuildPlayerControlsAndCamera())
        {
            Notify("Cannot Rebuild Player Controls",
                $"Assets/Scenes/{GameplaySceneName}.unity could not be opened. Nothing was written.");
            return;
        }

        Notify("Player Controls + Camera Rebuilt",
            "Player:\n" +
            "  PlayerInput -> InputSystem_Actions.inputactions (Player map)\n" +
            "  PlayerInputRouter replaces PlayerInputHandler\n" +
            "  PlayerController wired: rb, animator, ground checker, router, camera pivot\n\n" +
            "Camera:\n" +
            "  Main Camera Rig / CameraPivot / Main Camera\n" +
            "  ThirdPersonCamera: target, pivot, router\n" +
            "  CameraShake: third person camera\n\n" +
            "Consumers wired: SpellManager, InteractionController, PauseManager, TutorialManager");
    }

    [MenuItem("Tiny Wizard/Build Vertical Slice/8 - Build Sounds + Effects", priority = 29)]
    public static void BuildFeedback()
    {
        if (!EnsureGameplaySceneOpen()) return;

        FeedbackBuilder.Build();
        SaveActiveScene();
    }

    [MenuItem("Tiny Wizard/Build Vertical Slice/7 - Build Player Visual", priority = 28)]
    public static void BuildPlayerVisual()
    {
        if (!EnsureGameplaySceneOpen()) return;

        AnimatorSetupHelper.BuildPlayerVisual();
        SaveActiveScene();
    }

    [MenuItem("Tiny Wizard/Build Vertical Slice/6 - Build HUD + Pause Menu", priority = 27)]
    public static void BuildHudAndPauseMenuMenu()
    {
        if (!BuildHudAndPauseMenu())
        {
            Notify("Cannot Build HUD",
                $"Assets/Scenes/{GameplaySceneName}.unity could not be opened. Nothing was written.");
            return;
        }

        Notify("HUD + Pause Menu Built",
            "HealthUI with death overlay, mana bar sprite,\n" +
            "and Resume / Restart / Main Menu buttons on PauseCanvas.");
    }

    // ==================================================================
    // HUD + PAUSE MENU
    // ==================================================================

    private static void Place(Transform element, Vector2 position)
    {
        if (element == null) return;
        ((RectTransform)element).anchoredPosition = position;
        EditorUtility.SetDirty(element);
    }

    private static void LayOutBars()
    {
        HealthUI health = Object.FindFirstObjectByType<HealthUI>();
        if (health != null)
        {
            SetBar(health.transform.Find("HealthBar_Fill"), health.transform.Find("HealthText"));
        }

        ManaUI mana = Object.FindFirstObjectByType<ManaUI>();
        if (mana == null) return;
        SetBar(mana.transform.Find("ManaBar_Fill"), mana.transform.Find("ManaText"));

        // The icon has no artwork yet; an empty square over the bar only hides it.
        Transform icon = mana.transform.Find("SpellIcon");
        if (icon != null) icon.GetComponent<Image>().enabled = icon.GetComponent<Image>().sprite != null;

        RectTransform label = mana.transform.Find("SpellNameText") as RectTransform;
        if (label != null)
        {
            label.anchorMin = Vector2.zero;
            label.anchorMax = new Vector2(1f, 0f);
            label.pivot = new Vector2(0.5f, 1f);
            label.sizeDelta = new Vector2(0f, 30f);
            label.anchoredPosition = new Vector2(0f, -4f);
            Text text = label.GetComponent<Text>();
            text.fontSize = 22;
            text.alignment = TextAnchor.UpperCenter;
        }
    }

    private static void BuildCrosshair()
    {
        SpellManager spells = Object.FindFirstObjectByType<SpellManager>();
        ManaUI hud = Object.FindFirstObjectByType<ManaUI>();
        if (spells == null || hud == null || Object.FindFirstObjectByType<CrosshairUI>() != null) return;

        GameObject root = new GameObject("Crosshair", typeof(RectTransform));
        root.transform.SetParent(hud.transform.parent, false);
        root.transform.SetAsFirstSibling();
        foreach (Vector2 size in new[] { new Vector2(32f, 5f), new Vector2(5f, 32f) })
        {
            GameObject bar = new GameObject("Bar", typeof(RectTransform), typeof(Image), typeof(Outline));
            bar.transform.SetParent(root.transform, false);
            ((RectTransform)bar.transform).sizeDelta = size;
            bar.GetComponent<Image>().raycastTarget = false;
            Outline outline = bar.GetComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = new Vector2(3f, 3f);
        }

        SerializedObject so = new SerializedObject(root.AddComponent<CrosshairUI>());
        so.FindProperty("spells").objectReferenceValue = spells;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetBar(Transform fill, Transform label)
    {
        // Filled needs a sprite, and it stretches rounded ones, so use a plain square.
        if (fill != null) fill.GetComponent<Image>().sprite = SquareSprite();
        if (label == null) return;
        Text text = label.GetComponent<Text>();
        text.fontSize = 20;
        text.alignment = TextAnchor.MiddleCenter;
    }

    private static Sprite SquareSprite()
    {
        const string path = "Assets/Materials/UISquare.png";
        if (AssetDatabase.LoadAssetAtPath<Sprite>(path) == null)
        {
            Texture2D square = new Texture2D(4, 4);
            Color[] white = new Color[16];
            for (int i = 0; i < white.Length; i++) white[i] = Color.white;
            square.SetPixels(white);
            System.IO.File.WriteAllBytes(path, square.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static bool BuildHudAndPauseMenu()
    {
        if (!EnsureGameplaySceneOpen()) return false;

        if (Object.FindFirstObjectByType<HealthUI>() == null) HealthSetupWindow.CreateHealthUI();

        LayOutBars();
        BuildCrosshair();

        PauseManager pause = Object.FindFirstObjectByType<PauseManager>();
        if (pause == null || pause.pauseCanvas == null)
        {
            Debug.LogError("[VerticalSliceBuilder] No PauseManager with a pauseCanvas. Pause buttons not built.");
        }
        else
        {
            AddPauseButton(pause, "ResumeButton", "Resume", 40f, pause.Resume);
            AddPauseButton(pause, "RestartButton", "Restart", -50f, pause.Restart);
            AddPauseButton(pause, "MainMenuButton", "Main Menu", -140f, pause.MainMenu);

            // Same scaling as the HUD canvas, so the column fits any window size.
            CanvasScaler scaler = pause.pauseCanvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            Place(pause.pauseCanvas.transform.Find("PauseText"), new Vector2(0f, 160f));
            Place(pause.pauseCanvas.transform.Find("ResumeButton"), new Vector2(0f, 40f));
            Place(pause.pauseCanvas.transform.Find("RestartButton"), new Vector2(0f, -50f));
            Place(pause.pauseCanvas.transform.Find("MainMenuButton"), new Vector2(0f, -140f));
        }

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        SaveActiveScene();
        return true;
    }

    private static void AddPauseButton(PauseManager pause, string name, string label, float yOffset, UnityAction onClick)
    {
        Transform parent = pause.pauseCanvas.transform;
        Transform existing = parent.Find(name);
        if (existing != null) Object.DestroyImmediate(existing.gameObject);

        GameObject button = CreateButton(name, parent, label, yOffset);
        UnityEventTools.AddPersistentListener(button.GetComponent<Button>().onClick, onClick);
    }

    // ==================================================================
    // UI INPUT (EVENT SYSTEM)
    // ==================================================================

    /// <summary>
    /// Guarantees each scene has exactly one EventSystem driven by the New Input
    /// System. Legacy StandaloneInputModule is deliberately not used: the project
    /// runs with activeInputHandler = 1 (New only), so it would never receive input.
    ///
    /// Idempotent - an existing correct EventSystem is left alone.
    /// </summary>
    private static bool FixUiInput()
    {
        InputActionAsset uiActions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(DefaultActionsPath);
        if (uiActions == null)
        {
            Debug.LogError($"[VerticalSliceBuilder] Missing default actions asset: {DefaultActionsPath}");
            return false;
        }

        if (!EnsureGameplaySceneOpen()) return false;

        EnsureEventSystem(uiActions);

        ApplyAll();
        SaveActiveScene();

        return FixMainMenuSceneUi(uiActions);
    }

    /// <summary>
    /// Guarantees the open scene has an EventSystem driven by the New Input
    /// System.
    /// </summary>
    private static void EnsureEventSystem(InputActionAsset uiActions)
    {
        EventSystem existing = UnityEngine.Object.FindFirstObjectByType<EventSystem>();
        if (existing == null)
        {
            GameObject go = Empty(EventSystemName, null, Vector3.zero);
            existing = go.AddComponent<EventSystem>();
            Debug.Log("[VerticalSliceBuilder] Added missing EventSystem.");
        }

        // The input module lives alongside the EventSystem, and only one may be active.
        foreach (BaseInputModule stale in existing.GetComponents<BaseInputModule>())
        {
            if (stale is InputSystemUIInputModule) continue;
            Debug.LogWarning($"[VerticalSliceBuilder] Removing {stale.GetType().Name}; " +
                             "the project uses the New Input System only.");
            UnityEngine.Object.DestroyImmediate(stale);
        }

        InputSystemUIInputModule module = existing.GetComponent<InputSystemUIInputModule>();
        bool created = module == null;
        if (created) module = existing.gameObject.AddComponent<InputSystemUIInputModule>();

        if (module.actionsAsset != uiActions)
        {
            // The setter rebuilds every InputActionReference and re-hooks them.
            module.actionsAsset = uiActions;
            Debug.Log($"[VerticalSliceBuilder] Assigned '{uiActions.name}' UI actions to {EventSystemName}.");
        }
        else if (created)
        {
            Debug.Log("[VerticalSliceBuilder] Added InputSystemUIInputModule (actions already assigned).");
        }

        // The EventSystem must be active and must not be a child of any canvas,
        // so it is kept as a root object with a stable name.
        existing.gameObject.name = EventSystemName;
        existing.gameObject.transform.SetParent(null, false);
        existing.gameObject.SetActive(true);
    }

    /// <summary>
    /// The main menu is built into a brand new scene, so the EventSystem has to be
    /// fixed there too. The scene file is reloaded and amended rather than rebuilt
    /// so hand edits to it are preserved.
    /// </summary>
    private static bool FixMainMenuSceneUi(InputActionAsset uiActions)
    {
        string path = $"{ScenesFolder}/{MainMenuSceneName}.unity";
        if (!File.Exists(path)) return true;

        Scene gameplay = SceneManager.GetActiveScene();
        string gameplayPath = gameplay.path;

        EditorSceneManager.OpenScene(path);
        EnsureEventSystem(uiActions);
        ApplyAll();
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());

        EditorSceneManager.OpenScene(gameplayPath);
        return true;
    }

    // ==================================================================
    // PLAYER CONTROLS + CAMERA
    // ==================================================================

    /// <summary>
    /// Rebuilds the whole player control and camera architecture from the scripts,
    /// deterministically and idempotently.
    ///
    /// It exists because every part of this chain is a serialized reference. The old
    /// runtime scripts papered over missing references with scene-wide searches, so a
    /// half-wired scene produced a quietly broken game instead of an error. The wiring
    /// is done here, in the editor, where it can be inspected, and the runtime scripts
    /// only validate.
    ///
    /// Safe to re-run: existing correct objects are reused, not duplicated.
    /// </summary>
    private static bool RebuildPlayerControlsAndCamera()
    {
        InputActionAsset actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(DefaultActionsPath);
        if (actions == null)
        {
            Debug.LogError($"[VerticalSliceBuilder] Missing '{DefaultActionsPath}'. " +
                           "Player input cannot be wired.");
            return false;
        }

        if (!EnsureGameplaySceneOpen()) return false;

        GameObject player = GameObject.FindWithTag("Player");
        if (player == null)
        {
            Debug.LogError("[VerticalSliceBuilder] No object tagged 'Player'. " +
                           "Player controls not rebuilt.");
            return false;
        }

        RemoveLegacyInputHandler(player);

        PlayerInputRouter router = EnsureComponent<PlayerInputRouter>(player);
        PlayerController controller = EnsureComponent<PlayerController>(player);
        PlayerInput playerInput = EnsureComponent<PlayerInput>(player);

        AssignPlayerActions(playerInput, actions);

        // The router subscribes to the actions itself. The default, Send Messages, also
        // calls its private OnMove/OnJump/... with the wrong argument and throws per press.
        playerInput.notificationBehavior = PlayerNotifications.InvokeCSharpEvents;
        EditorUtility.SetDirty(playerInput);

        // Serialized rather than left to the router's GetComponent fallback, so the
        // control chain is fully inspectable and the validator can prove it.
        Set(router, "playerInput", (Object)playerInput);
        Set(router, "actionMapName", "Player");

        Transform cameraTarget = EnsureChild(player.transform, CameraTargetName, new Vector3(0f, 1.4f, 0f));
        Transform castOrigin = EnsureChild(player.transform, CastOriginName, new Vector3(0f, 1.3f, 0.7f));

        // Camera rig first: the controller needs the pivot to build its movement basis.
        Transform pivot = BuildCameraRig(out Camera gameplayCamera);

        GroundChecker groundChecker = EnsureComponent<GroundChecker>(player);
        Animator animator = player.GetComponentInChildren<Animator>();

        WireCamera(gameplayCamera, pivot, cameraTarget, router);
        WirePlayerController(controller, player, router, groundChecker, animator, pivot);
        WireSpells(player, router, castOrigin, pivot, animator);
        WireInteraction(player, router, gameplayCamera);
        WirePauseAndTutorial(router);

        ApplyAll();
        SaveActiveScene();

        Debug.Log("[VerticalSliceBuilder] Player controls and camera rebuilt.");
        return true;
    }

    /// <summary>
    /// Deletes the retired PlayerInputHandler and any script left dangling by that
    /// deletion. Matched by type name rather than by type, because the script asset
    /// may already be gone, in which case Unity reports a null MonoBehaviour that
    /// DestroyImmediate cannot touch directly.
    /// </summary>
    private static void RemoveLegacyInputHandler(GameObject player)
    {
        int removed = 0;

        foreach (MonoBehaviour behaviour in player.GetComponents<MonoBehaviour>())
        {
            if (behaviour == null) continue;
            if (behaviour.GetType().Name != "PlayerInputHandler") continue;

            Object.DestroyImmediate(behaviour);
            removed++;
        }

        int orphans = GameObjectUtility.RemoveMonoBehavioursWithMissingScript(player);
        if (orphans > 0)
            Debug.LogWarning($"[VerticalSliceBuilder] Removed {orphans} missing script(s) from " +
                             $"'{player.name}' (likely a deleted PlayerInputHandler).");

        if (removed > 0)
            Debug.Log($"[VerticalSliceBuilder] Removed {removed} PlayerInputHandler component(s).");
    }

    /// <summary>
    /// Points PlayerInput at the shared actions asset and the gameplay map, so the
    /// router resolves "Player" and the EventSystem resolves "UI" from one file.
    /// </summary>
    private static void AssignPlayerActions(PlayerInput playerInput, InputActionAsset actions)
    {
        SerializedObject so = new SerializedObject(playerInput);

        SerializedProperty actionField = so.FindProperty("m_Actions");
        if (actionField.objectReferenceValue != actions)
        {
            actionField.objectReferenceValue = actions;
            Debug.Log($"[VerticalSliceBuilder] PlayerInput.actions -> '{actions.name}'.");
        }

        SerializedProperty mapField = so.FindProperty("m_DefaultActionMap");
        if (mapField != null && mapField.stringValue != "Player")
        {
            mapField.stringValue = "Player";
            Debug.Log("[VerticalSliceBuilder] PlayerInput.defaultActionMap -> 'Player'.");
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(playerInput);
    }

    /// <summary>
    /// Produces Main Camera Rig / CameraPivot / Main Camera, reusing whatever already
    /// exists. The old flat "Main Camera" and loose "CameraPivot" are migrated into the
    /// rig rather than deleted, so a saved scene keeps its camera position and any
    /// other component that happened to be on the camera.
    /// </summary>
    private static Transform BuildCameraRig(out Camera gameplayCamera)
    {
        Camera cam = Camera.main;
        if (cam == null) cam = UnityEngine.Object.FindFirstObjectByType<Camera>();

        if (cam == null)
        {
            GameObject camGO = new GameObject("Main Camera", typeof(Camera));
            camGO.tag = "MainCamera";
            cam = camGO.GetComponent<Camera>();
        }

        // Reuse a loose top-level pivot from the previous layout, else create one.
        Transform pivot = GameObject.Find(CameraPivotName)?.transform;

        GameObject rig = GameObject.Find(CameraRigName);
        if (rig == null)
        {
            rig = new GameObject(CameraRigName);
            Debug.Log("[VerticalSliceBuilder] Created 'Main Camera Rig'.");
        }

        // A pivot that is already inside the rig wins; one that is a loose root is
        // adopted into it.
        if (pivot != null && pivot.parent != rig.transform)
        {
            if (pivot.GetComponent<Camera>() == null)
            {
                pivot.SetParent(rig.transform, false);
                Debug.Log($"[VerticalSliceBuilder] Moved existing '{CameraPivotName}' under '{CameraRigName}'.");
            }
            else pivot = null;
        }

        if (pivot == null)
        {
            GameObject pivotGO = new GameObject(CameraPivotName);
            pivotGO.transform.SetParent(rig.transform, false);
            pivot = pivotGO.transform;
        }

        pivot.name = CameraPivotName;

        // The camera becomes a child of the pivot so orbit rotation is inherited
        // instead of being recomputed in world space each frame.
        if (cam.transform.parent != pivot)
        {
            cam.transform.SetParent(pivot, false);
            cam.transform.localPosition = new Vector3(0f, 0f, -DefaultCameraDistance);
            cam.transform.localRotation = Quaternion.identity;
            Debug.Log("[VerticalSliceBuilder] Re-parented the camera under the pivot.");
        }

        if (cam.GetComponent<AudioListener>() == null)
        {
            cam.gameObject.AddComponent<AudioListener>();
            Debug.Log("[VerticalSliceBuilder] Added missing AudioListener to the gameplay camera.");
        }

        gameplayCamera = cam;
        return pivot;
    }

    /// <summary>
    /// Places ThirdPersonCamera and CameraShake on the camera and assigns every
    /// reference. Both live on the same GameObject by design: the camera publishes
    /// the base transform and the shake adds to it in the same frame, and neither
    /// should have to search the scene to find the other.
    /// </summary>
    private static void WireCamera(Camera gameplayCamera, Transform pivot, Transform cameraTarget,
        PlayerInputRouter router)
    {
        if (gameplayCamera == null) return;

        ThirdPersonCamera follow = EnsureComponent<ThirdPersonCamera>(gameplayCamera.gameObject);
        CameraShake shake = EnsureComponent<CameraShake>(gameplayCamera.gameObject);

        Set(follow, "target", (Object)cameraTarget);
        Set(follow, "cameraPivot", (Object)pivot);
        Set(follow, "input", (Object)router);

        Set(follow, "distance", DefaultCameraDistance);
        Set(follow, "minDistance", 1f);
        Set(follow, "maxDistance", 8f);
        Set(follow, "heightOffset", 1.4f);

        Set(shake, "thirdPersonCamera", (Object)follow);
    }

    private static void WirePlayerController(PlayerController controller, GameObject player,
        PlayerInputRouter router, GroundChecker groundChecker, Animator animator, Transform pivot)
    {
        Set(controller, "rb", (Object)player.GetComponent<Rigidbody>());
        Set(controller, "animator", (Object)animator);
        Set(controller, "groundChecker", (Object)groundChecker);

        // Everything solid is ground. The vertical sweep stops on every layer, so a
        // narrower mask would strand the player on props it could not jump off.
        Set(groundChecker, "groundLayer", ~0);
        Set(controller, "input", (Object)router);

        // The movement basis must be the pivot, not the camera: using the camera
        // would tilt movement when the player looks up or down.
        Set(controller, "cameraTransform", (Object)pivot);

        Set(controller, "walkSpeed", 5f);
        Set(controller, "sprintSpeed", 8f);
        Set(controller, "acceleration", 20f);
        Set(controller, "deceleration", 15f);
        Set(controller, "airControl", 0.4f);
        Set(controller, "rotationSpeed", 720f);
        Set(controller, "jumpForce", 7f);
        Set(controller, "gravity", 1f);
    }

    private static void WireSpells(GameObject player, PlayerInputRouter router,
        Transform castOrigin, Transform pivot, Animator animator)
    {
        SpellManager spells = player.GetComponent<SpellManager>();
        if (spells == null) return;

        Set(spells, "input", (Object)router);
        Set(spells, "castOrigin", (Object)castOrigin);

        // Spells fire along the camera's look direction, not the body facing.
        Set(spells, "castDirectionSource", (Object)pivot);
        Set(spells, "playerAnimator", (Object)animator);

        // Retired spells.
        foreach (string retired in new[] { "FreezeSpell", "BounceSpell" })
        {
            Transform old = player.transform.Find(retired);
            if (old != null) Object.DestroyImmediate(old.gameObject);
        }

        Set(spells, "spells", new Object[]
        {
            EnsureSpell<AttackSpell>(player, 0, "Fireball", 10f, 0.6f, 60f),
            EnsureSpell<LightningSpell>(player, 1, "Lightning", 20f, 1.2f, 18f),
            EnsureSpell<ShockwaveSpell>(player, 2, "Shockwave", 25f, 2f, 5f),
        });
    }

    /// <summary>Finds or creates a spell. One that already has a name keeps its tuning.</summary>
    private static SpellBase EnsureSpell<T>(GameObject player, int slot, string displayName,
        float mana, float cooldown, float range) where T : SpellBase
    {
        T spell = EnsureComponent<T>(EnsureChild(player.transform, typeof(T).Name, Vector3.zero).gameObject);
        if (spell.SpellName != "Spell") return spell;

        Set(spell, "spellName", displayName);
        Set(spell, "spellTypeIndex", slot);
        Set(spell, "manaCost", mana);
        Set(spell, "cooldownDuration", cooldown);
        Set(spell, "castRange", range);
        Set(spell, "castDelay", 0.1f);
        if (spell is AttackSpell) Set(spell, "hitRadius", 1f);
        return spell;
    }

    private static void WireInteraction(GameObject player, PlayerInputRouter router, Camera gameplayCamera)
    {
        InteractionController interaction = player.GetComponent<InteractionController>();
        if (interaction == null) return;

        Set(interaction, "input", (Object)router);
        Set(interaction, "interactionCamera", (Object)gameplayCamera);
    }

    private static void WirePauseAndTutorial(PlayerInputRouter router)
    {
        PauseManager pause = UnityEngine.Object.FindFirstObjectByType<PauseManager>();
        if (pause != null) Set(pause, "input", (Object)router);

        TutorialManager tutorial = UnityEngine.Object.FindFirstObjectByType<TutorialManager>();
        if (tutorial != null) Set(tutorial, "input", (Object)router);
    }

    /// <summary>
    /// Adds a component if missing. Deliberately does not remove unexpected extra
    /// components, so this stays a repair tool rather than a destructive rebuild.
    /// </summary>
    private static T EnsureComponent<T>(GameObject target) where T : Component
    {
        T existing = target.GetComponent<T>();
        if (existing != null) return existing;

        T added = target.AddComponent<T>();
        Debug.Log($"[VerticalSliceBuilder] Added missing {typeof(T).Name} to '{target.name}'.");
        return added;
    }

    /// <summary>
    /// Finds a child by name, creating it at the given local position if absent.
    /// </summary>
    private static Transform EnsureChild(Transform parent, string childName, Vector3 localPosition)
    {
        foreach (Transform child in parent)
        {
            if (child.name == childName) return child;
        }

        GameObject go = new GameObject(childName);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        Debug.Log($"[VerticalSliceBuilder] Added missing child '{childName}' under '{parent.name}'.");
        return go.transform;
    }


    // ==================================================================
    // ENEMY PREFABS
    // ==================================================================

    private static void BuildEnemyPrefabs()
    {
        EnsureFolder(MaterialFolder);
        EnsureFolder(EnemyPrefabFolder);

        BuildCockroach();
        BuildSpider();
        BuildFly();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static string[] EnemyPrefabPaths()
    {
        string[] paths =
        {
            $"{EnemyPrefabFolder}/Cockroach.prefab",
            $"{EnemyPrefabFolder}/Spider.prefab",
            $"{EnemyPrefabFolder}/Fly.prefab",
        };

        List<string> found = new List<string>();
        foreach (string p in paths)
        {
            if (File.Exists(p)) found.Add(p);
        }
        return found.ToArray();
    }

    private static GameObject BuildCockroach()
    {
        GameObject root = CreateEnemyRoot("Cockroach", new Vector3(0.32f, 0.24f, 0.12f), 0.28f, 0.2f);

        GameObject visuals = new GameObject("Visuals");
        visuals.transform.SetParent(root.transform, false);
        Material shell = GetOrCreateMaterial("Cockroach_Shell", new Color(0.18f, 0.12f, 0.08f));
        Material head = GetOrCreateMaterial("Cockroach_Head", new Color(0.12f, 0.08f, 0.05f));

        Renderer body = Primitive(PrimitiveType.Sphere, "Body", visuals.transform,
            new Vector3(0f, 0.12f, 0f), new Vector3(0.34f, 0.22f, 0.5f), shell).GetComponent<Renderer>();
        Primitive(PrimitiveType.Sphere, "Head", visuals.transform,
            new Vector3(0f, 0.11f, 0.28f), new Vector3(0.2f, 0.16f, 0.18f), head);
        Primitive(PrimitiveType.Sphere, "Antenna_L", visuals.transform,
            new Vector3(-0.07f, 0.14f, 0.4f), new Vector3(0.02f, 0.02f, 0.14f), head);
        Primitive(PrimitiveType.Sphere, "Antenna_R", visuals.transform,
            new Vector3(0.07f, 0.14f, 0.4f), new Vector3(0.02f, 0.02f, 0.14f), head);

        GameObject attackPoint = Empty("AttackPoint", root.transform, new Vector3(0f, 0.12f, 0.3f));
        GameObject detectionPoint = Empty("DetectionPoint", root.transform, new Vector3(0f, 0.2f, 0.1f));

        CockroachEnemy type = root.AddComponent<CockroachEnemy>();
        Set(type, "moveSpeed", 2.2f);
        Set(type, "chaseSpeed", 4.5f);
        Set(type, "chargeSpeed", 9f);
        Set(type, "chargeDuration", 0.5f);
        Set(type, "useChargeAttack", true);
        Set(type, "directionChangeInterval", 0.8f);

        EnemyHealth health = root.GetComponent<EnemyHealth>();
        Set(health, "maxHealth", 40f);
        Set(health, "enemyRenderer", body);

        EnemyAttack attack = root.GetComponent<EnemyAttack>();
        Set(attack, "attackRange", 0.9f);
        Set(attack, "attackDamage", 8f);
        Set(attack, "attackCooldown", 1.4f);
        Set(attack, "attackRadius", 0.45f);
        Set(attack, "applyKnockback", true);
        Set(attack, "knockbackForce", 4f);
        Set(attack, "attackPoint", attackPoint.transform);
        Set(attack, "useAnimationEvents", false);
        Set(attack, "autoHitDelay", 0.15f);
        Set(attack, "maxAttackDuration", 0.5f);

        EnemyDetection detection = root.GetComponent<EnemyDetection>();
        Set(detection, "detectionRadius", 6f);
        Set(detection, "chaseRange", 11f);
        Set(detection, "fieldOfView", 360f);
        Set(detection, "loseTargetDelay", 3f);
        Set(detection, "detectionPoint", detectionPoint.transform);

        AssignPatrol(root.transform, 0.8f, 0.1f);
        WireCommon(root, body);

        return SavePrefab(root, "Cockroach");
    }

    private static GameObject BuildSpider()
    {
        GameObject root = CreateEnemyRoot("Spider", new Vector3(0.3f, 0.3f, 0.18f), 0.3f, 0.3f);

        GameObject visuals = new GameObject("Visuals");
        visuals.transform.SetParent(root.transform, false);
        Material bodyMat = GetOrCreateMaterial("Spider_Body", new Color(0.15f, 0.13f, 0.16f));
        Material legMat = GetOrCreateMaterial("Spider_Leg", new Color(0.1f, 0.09f, 0.11f));

        Renderer body = Primitive(PrimitiveType.Sphere, "Body", visuals.transform,
            new Vector3(0f, 0.2f, -0.08f), new Vector3(0.34f, 0.28f, 0.38f), bodyMat).GetComponent<Renderer>();
        Primitive(PrimitiveType.Sphere, "Head", visuals.transform,
            new Vector3(0f, 0.18f, 0.22f), new Vector3(0.24f, 0.2f, 0.22f), bodyMat);

        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < 4; i++)
            {
                float z = 0.18f - i * 0.13f;
                GameObject leg = Primitive(PrimitiveType.Cube, $"Leg_{side}_{i}", visuals.transform,
                    new Vector3(side * 0.2f, 0.14f, z), new Vector3(0.28f, 0.04f, 0.04f), legMat);
                leg.transform.localRotation = Quaternion.Euler(0f, side * -25f, side * 20f);
            }
        }

        GameObject attackPoint = Empty("AttackPoint", root.transform, new Vector3(0f, 0.2f, 0.3f));
        GameObject detectionPoint = Empty("DetectionPoint", root.transform, new Vector3(0f, 0.3f, 0.1f));

        SpiderEnemy type = root.AddComponent<SpiderEnemy>();
        Set(type, "moveSpeed", 2.6f);
        Set(type, "chaseSpeed", 5f);
        Set(type, "lungeDistance", 3.5f);
        Set(type, "lungeSpeed", 11f);
        Set(type, "lungeDuration", 0.4f);
        Set(type, "aggroRange", 8f);
        Set(type, "hasWebAttack", false);

        EnemyHealth health = root.GetComponent<EnemyHealth>();
        Set(health, "maxHealth", 55f);
        Set(health, "enemyRenderer", body);

        EnemyAttack attack = root.GetComponent<EnemyAttack>();
        Set(attack, "attackRange", 0.9f);
        Set(attack, "attackDamage", 12f);
        Set(attack, "attackCooldown", 1.8f);
        Set(attack, "attackRadius", 0.5f);
        Set(attack, "applyKnockback", true);
        Set(attack, "knockbackForce", 5f);
        Set(attack, "attackPoint", attackPoint.transform);
        // The lunge drives the impact timing, so the auto-hit fallback stays off.
        Set(attack, "useAnimationEvents", true);
        Set(attack, "autoHitDelay", 0.12f);
        Set(attack, "maxAttackDuration", 0.6f);

        EnemyDetection detection = root.GetComponent<EnemyDetection>();
        Set(detection, "detectionRadius", 5f);
        Set(detection, "chaseRange", 9f);
        Set(detection, "fieldOfView", 360f);
        Set(detection, "loseTargetDelay", 4f);
        Set(detection, "detectionPoint", detectionPoint.transform);

        AssignPatrol(root.transform, 1.1f, 0.15f);
        WireCommon(root, body);

        return SavePrefab(root, "Spider");
    }

    private static GameObject BuildFly()
    {
        GameObject root = CreateEnemyRoot("Fly", new Vector3(0.2f, 0.2f, 1.1f), 0.2f, 0.2f);

        // On the visible body, or shots at the fly pass through it.
        root.GetComponent<CapsuleCollider>().center = new Vector3(0f, 1.1f, 0f);

        GameObject visuals = new GameObject("Visuals");
        visuals.transform.SetParent(root.transform, false);
        Material thoraxMat = GetOrCreateMaterial("Fly_Thorax", new Color(0.2f, 0.19f, 0.22f));
        Material wingMat = GetOrCreateMaterial("Fly_Wing", new Color(0.85f, 0.9f, 0.95f));
        Material eyeMat = GetOrCreateMaterial("Fly_Eye", new Color(0.8f, 0.15f, 0.1f));

        Renderer body = Primitive(PrimitiveType.Sphere, "Body", visuals.transform,
            new Vector3(0f, 1.1f, 0f), new Vector3(0.22f, 0.2f, 0.34f), thoraxMat).GetComponent<Renderer>();
        Primitive(PrimitiveType.Sphere, "Wing_L", visuals.transform,
            new Vector3(-0.16f, 1.16f, -0.02f), new Vector3(0.26f, 0.02f, 0.16f), wingMat);
        Primitive(PrimitiveType.Sphere, "Wing_R", visuals.transform,
            new Vector3(0.16f, 1.16f, -0.02f), new Vector3(0.26f, 0.02f, 0.16f), wingMat);
        Primitive(PrimitiveType.Sphere, "Eye_L", visuals.transform,
            new Vector3(-0.07f, 1.13f, 0.14f), new Vector3(0.07f, 0.07f, 0.07f), eyeMat);
        Primitive(PrimitiveType.Sphere, "Eye_R", visuals.transform,
            new Vector3(0.07f, 1.13f, 0.14f), new Vector3(0.07f, 0.07f, 0.07f), eyeMat);

        GameObject attackPoint = Empty("AttackPoint", root.transform, new Vector3(0f, 1.1f, 0.2f));
        GameObject detectionPoint = Empty("DetectionPoint", root.transform, new Vector3(0f, 1.2f, 0f));

        FlyEnemy type = root.AddComponent<FlyEnemy>();
        Set(type, "moveSpeed", 3f);
        Set(type, "chaseSpeed", 5.5f);
        Set(type, "flyHeight", 2.2f);
        Set(type, "hoverAmplitude", 0.3f);
        Set(type, "circleRadius", 2.5f);
        Set(type, "circleSpeed", 2f);
        Set(type, "diveSpeed", 9f);
        Set(type, "diveDuration", 0.6f);
        Set(type, "windupDuration", 0.4f);
        Set(type, "minDiveCooldown", 2f);

        EnemyHealth health = root.GetComponent<EnemyHealth>();
        Set(health, "maxHealth", 30f);
        Set(health, "enemyRenderer", body);

        EnemyAttack attack = root.GetComponent<EnemyAttack>();
        Set(attack, "attackRange", 0.9f);
        Set(attack, "attackDamage", 10f);
        Set(attack, "attackCooldown", 2f);
        Set(attack, "attackRadius", 0.5f);
        Set(attack, "applyKnockback", true);
        Set(attack, "knockbackForce", 3f);
        Set(attack, "attackPoint", attackPoint.transform);
        // The dive drives the impact timing, so the auto-hit fallback stays off.
        Set(attack, "useAnimationEvents", true);
        Set(attack, "autoHitDelay", 0.1f);
        Set(attack, "maxAttackDuration", 0.7f);

        EnemyDetection detection = root.GetComponent<EnemyDetection>();
        Set(detection, "detectionRadius", 7f);
        Set(detection, "chaseRange", 12f);
        Set(detection, "fieldOfView", 360f);
        Set(detection, "loseTargetDelay", 3.5f);
        Set(detection, "detectionPoint", detectionPoint.transform);

        AssignPatrol(root.transform, 1.4f, 1.2f);
        WireCommon(root, body);

        return SavePrefab(root, "Fly");
    }

    /// <summary>
    /// Shared enemy skeleton. Every prefab gets the full state-machine component
    /// set, two spatial AudioSources, a NavMeshAgent sized to match the baked
    /// TinyAgent NavMesh, and a small local patrol loop.
    /// </summary>
    private static GameObject CreateEnemyRoot(string name, Vector3 colliderSize, float colliderRadius, float colliderHeight)
    {
        GameObject root = new GameObject(name);
        root.layer = 0;

        NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
        agent.agentTypeID = TinyAgentTypeId;
        agent.radius = TinyAgentRadius;
        agent.height = TinyAgentHeight;
        agent.baseOffset = 0f;
        agent.speed = 3f;
        agent.acceleration = 8f;
        agent.angularSpeed = 720f;
        agent.stoppingDistance = 0.3f;
        agent.autoBraking = true;
        agent.avoidancePriority = 50;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;

        CapsuleCollider collider = root.AddComponent<CapsuleCollider>();
        collider.radius = colliderRadius;
        collider.height = Mathf.Max(colliderHeight, colliderRadius * 2f);
        collider.center = new Vector3(0f, colliderSize.y, 0f);
        collider.isTrigger = false;

        root.AddComponent<EnemyStateMachine>();
        root.AddComponent<EnemyPatrol>();
        root.AddComponent<EnemyDetection>();
        root.AddComponent<EnemyAttack>();
        root.AddComponent<EnemyHealth>();
        root.AddComponent<EnemyAnimator>();
        root.AddComponent<EnemyAudioHandler>();
        root.AddComponent<EnemyVFXHandler>();

        Empty("VFXRoot", root.transform, Vector3.zero);

        GameObject audioRoot = Empty("AudioRoot", root.transform, Vector3.zero);
        AudioSource sfx = CreateSpatialAudio("SFXSource", audioRoot.transform);
        AudioSource loop = CreateSpatialAudio("LoopSource", audioRoot.transform);
        loop.loop = true;

        EnemyAudioHandler audio = root.GetComponent<EnemyAudioHandler>();
        Set(audio, "sfxSource", sfx);
        Set(audio, "loopSource", loop);
        Set(audio, "sfxVolume", 0.7f);
        Set(audio, "loopVolume", 0.35f);

        return root;
    }

    private static void WireCommon(GameObject root, Renderer bodyRenderer)
    {
        // Reference the collider/agent/visual explicitly so the Inspector shows them.
        EnemyBase type = root.GetComponent<EnemyBase>();
        Set(type, "navMeshAgent", root.GetComponent<NavMeshAgent>());
        Set(type, "enemyCollider", root.GetComponent<Collider>());

        EnemyHealth health = root.GetComponent<EnemyHealth>();
        Set(health, "enemyRenderer", bodyRenderer);
        Set(health, "enableHitFlash", true);
        Set(health, "hitFlashColor", new Color(1f, 0.4f, 0.4f));
        Set(health, "hitFlashDuration", 0.1f);
    }

    /// <summary>
    /// Small loop of local waypoints so each instance patrols around its own
    /// spawn point. Local (not world) offsets keep the loop valid in a prefab.
    /// </summary>
    private static void AssignPatrol(Transform root, float radius, float height)
    {
        Transform pointsRoot = Empty("PatrolPoints", root, Vector3.zero).transform;

        Transform[] waypoints = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            float angle = i * Mathf.PI * 0.5f;
            Vector3 local = new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
            waypoints[i] = Empty($"Patrol_{i + 1}", pointsRoot, local).transform;
        }

        EnemyPatrol patrol = root.GetComponent<EnemyPatrol>();
        Set(patrol, "waypoints", waypoints);
        Set(patrol, "randomPatrol", false);
        Set(patrol, "loopPatrol", true);
        Set(patrol, "patrolSpeed", 1.5f);
        Set(patrol, "waitTimeAtWaypoint", 1.2f);
        Set(patrol, "waypointReachedDistance", 0.3f);
    }

    private static AudioSource CreateSpatialAudio(string name, Transform parent)
    {
        GameObject go = Empty(name, parent, Vector3.zero);
        AudioSource src = go.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = false;
        src.spatialBlend = 1f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 1.5f;
        src.maxDistance = 14f;
        src.dopplerLevel = 0f;
        return src;
    }

    private static GameObject SavePrefab(GameObject root, string prefabName)
    {
        // SerializedObject edits only exist in memory until they are applied.
        ApplyAll();

        string path = $"{EnemyPrefabFolder}/{prefabName}.prefab";
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return saved;
    }

    // ==================================================================
    // ENCOUNTER
    // ==================================================================

    private static void BuildEncounter(string[] enemyPrefabPaths)
    {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.name != GameplaySceneName)
        {
            Notify("Wrong Scene",
                $"Open Assets/Scenes/{GameplaySceneName}.unity first. " +
                "Nothing was written to the scene.");
            return;
        }

        RemoveIfExists(StrayEnemyName);
        RemoveIfExists(EncounterRootName);
        RemoveIfExists(WinCanvasName);

        GameObject root = new GameObject(EncounterRootName);

        PositionPlayerAtStart();

        // Traversal obstacle: a low step the wizard jumps onto to reach the goal.
        GameObject step = Primitive(PrimitiveType.Cube, "BreadSlice_Step", root.transform,
            StepPosition, new Vector3(4f, 0.6f, 3f),
            GetOrCreateMaterial("BreadSlice_Step", new Color(0.83f, 0.63f, 0.31f)),
            keepCollider: true);
        step.isStatic = true;

        // Level goal trigger on top of the step.
        GameObject goal = new GameObject("LevelGoal", typeof(SphereCollider));
        goal.transform.SetParent(root.transform, false);
        goal.transform.position = StepPosition + new Vector3(0f, 0.6f, 0f);
        SphereCollider goalTrigger = goal.GetComponent<SphereCollider>();
        goalTrigger.isTrigger = true;
        goalTrigger.radius = 0.9f;

        LevelGoal levelGoal = goal.AddComponent<LevelGoal>();
        Set(levelGoal, "nextSceneName", MainMenuSceneName);
        Set(levelGoal, "winDelay", 1.5f);

        // Collectibles: mana on the approach, health on the step.
        CreateCollectible(root.transform, "Collectible_Health", Collectible.CollectibleType.HealthOrb,
            StepPosition + new Vector3(0f, 1.3f, 0f), 20,
            GetOrCreateMaterial("Orb_Health", new Color(1f, 0.35f, 0.4f)));

        CreateCollectible(root.transform, "Collectible_Mana", Collectible.CollectibleType.ManaOrb,
            new Vector3(0f, 0.5f, 15f), 25,
            GetOrCreateMaterial("Orb_Mana", new Color(0.35f, 0.6f, 1f)));

        // Spawn points + spawner.
        Transform[] spawnPoints = CreateSpawnPoints(root.transform);

        GameObject spawnerGO = new GameObject("EnemySpawner");
        spawnerGO.transform.SetParent(root.transform, false);
        EnemySpawner spawner = spawnerGO.AddComponent<EnemySpawner>();

        Object[] prefabs = new Object[enemyPrefabPaths.Length];
        for (int i = 0; i < enemyPrefabPaths.Length; i++)
            prefabs[i] = AssetDatabase.LoadAssetAtPath<GameObject>(enemyPrefabPaths[i]);

        Set(spawner, "enemyPrefabs", prefabs);
        Set(spawner, "spawnPoints", spawnPoints);
        Set(spawner, "baseEnemiesPerWave", 3);
        Set(spawner, "timeBetweenWaves", 6f);
        Set(spawner, "spawnDelay", 0.6f);
        Set(spawner, "maxWaves", 2);
        Set(spawner, "enemiesPerWaveIncrease", 1);
        Set(spawner, "waveDelayReduction", 0.5f);
        Set(spawner, "minWaveDelay", 3f);

        ApplyAll();

        // Win canvas is built last so LevelGoal can reference it.
        GameObject winCanvas = CreateWinCanvas();
        Set(levelGoal, "winCanvas", winCanvas);
        ApplyAll();

        EditorSceneManager.MarkSceneDirty(scene);
    }

    private static void PositionPlayerAtStart()
    {
        GameObject player = GameObject.FindWithTag("Player");
        if (player == null)
        {
            Debug.LogError("No object tagged 'Player' in the scene. Encounter player start skipped.");
            return;
        }

        player.transform.position = PlayerStart;
    }

    private static Transform[] CreateSpawnPoints(Transform root)
    {
        Transform pointsRoot = new GameObject("SpawnPoints").transform;
        pointsRoot.SetParent(root, false);

        Transform[] points = new Transform[SpawnPointPositions.Length];
        for (int i = 0; i < SpawnPointPositions.Length; i++)
        {
            GameObject go = Empty($"SpawnPoint_{i + 1}", pointsRoot, SpawnPointPositions[i]);
            points[i] = go.transform;
        }
        return points;
    }

    private static void CreateCollectible(Transform parent, string name, Collectible.CollectibleType type,
        Vector3 position, int value, Material material)
    {
        GameObject go = Primitive(PrimitiveType.Sphere, name, parent, position, Vector3.one * 0.3f,
            material, keepCollider: true);

        // Reuse the primitive's collider - a second collider would leave a solid
        // body the player collides with instead of walking through the pickup.
        SphereCollider trigger = go.GetComponent<SphereCollider>();
        if (trigger == null) trigger = go.AddComponent<SphereCollider>();
        trigger.isTrigger = true;
        trigger.radius = 0.55f;

        Collectible collectible = go.AddComponent<Collectible>();
        Set(collectible, "type", (int)type);
        Set(collectible, "value", value);
        Set(collectible, "rotateSpeed", 90f);
        Set(collectible, "bobHeight", 0.15f);
    }

    private static GameObject CreateWinCanvas()
    {
        GameObject canvasGO = new GameObject(WinCanvasName, typeof(RectTransform),
            typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        // A Quad is only used as a throwaway container. Strip its mesh rendering
        // so the Image is the only thing drawn.
        GameObject panel = Primitive(PrimitiveType.Quad, "Panel", canvasGO.transform,
            Vector3.zero, Vector3.one, null);

        MeshFilter meshFilter = panel.GetComponent<MeshFilter>();
        if (meshFilter != null) Object.DestroyImmediate(meshFilter);
        MeshRenderer meshRenderer = panel.GetComponent<MeshRenderer>();
        if (meshRenderer != null) Object.DestroyImmediate(meshRenderer);

        Image panelImage = panel.AddComponent<Image>();
        panelImage.color = new Color(0f, 0f, 0f, 0.75f);
        Stretch(panel);

        GameObject textGO = new GameObject("WinText", typeof(RectTransform), typeof(CanvasRenderer));
        textGO.transform.SetParent(canvasGO.transform, false);
        Text text = textGO.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = "LEVEL COMPLETE!";
        text.fontSize = 64;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        Stretch(textGO);

        canvasGO.SetActive(false);
        return canvasGO;
    }

    // ==================================================================
    // MAIN MENU
    // ==================================================================

    private static void CreateMainMenuScene()
    {
        EnsureFolder(ScenesFolder);
        string path = $"{ScenesFolder}/{MainMenuSceneName}.unity";

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        GameObject camGO = new GameObject("MainMenuCamera", typeof(Camera), typeof(AudioListener));
        camGO.tag = "MainCamera";
        camGO.transform.position = new Vector3(0f, 2f, -10f);
        camGO.transform.rotation = Quaternion.identity;
        Camera cam = camGO.GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.12f, 0.1f, 0.09f);
        cam.orthographic = true;

        GameObject canvasGO = new GameObject("MenuCanvas", typeof(RectTransform),
            typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        GameObject title = CreateLabel("Title", canvasGO.transform, "TINY WIZARD");
        title.GetComponent<Text>().fontSize = 96;
        RectTransform titleRT = title.GetComponent<RectTransform>();
        titleRT.anchorMin = new Vector2(0.5f, 0.8f);
        titleRT.anchorMax = new Vector2(0.5f, 0.8f);
        titleRT.pivot = new Vector2(0.5f, 0.5f);
        titleRT.anchoredPosition = Vector2.zero;
        titleRT.sizeDelta = new Vector2(1000f, 140f);

        GameObject mainPanel = new GameObject("MainPanel", typeof(RectTransform));
        mainPanel.transform.SetParent(canvasGO.transform, false);
        Stretch(mainPanel);

        GameObject settingsPanel = new GameObject("SettingsPanel", typeof(RectTransform));
        settingsPanel.transform.SetParent(canvasGO.transform, false);
        Stretch(settingsPanel);
        settingsPanel.SetActive(false);

        // The controller must exist before the buttons are wired, because it is
        // the persistent invocation target for the onClick listeners below.
        GameObject controllerGO = new GameObject("MainMenuController");
        MainMenuController controller = controllerGO.AddComponent<MainMenuController>();

        GameObject play = CreateButton("PlayButton", mainPanel.transform, "Play", 0f);
        GameObject settings = CreateButton("SettingsButton", mainPanel.transform, "Settings", -90f);
        GameObject quit = CreateButton("QuitButton", mainPanel.transform, "Quit", -180f);

        // The continue button is shown by MainMenuController.OnEnable when a save exists.
        GameObject continueBtn = CreateButton("ContinueButton", mainPanel.transform, "Continue", 90f);
        continueBtn.SetActive(false);

        GameObject settingsLabel = CreateLabel("SettingsLabel", settingsPanel.transform, "Settings\n\nComing soon");
        RectTransform settingsRT = settingsLabel.GetComponent<RectTransform>();
        settingsRT.anchorMin = new Vector2(0.5f, 0.6f);
        settingsRT.anchorMax = new Vector2(0.5f, 0.6f);
        settingsRT.anchoredPosition = Vector2.zero;
        settingsRT.sizeDelta = new Vector2(800f, 300f);
        settingsLabel.GetComponent<Text>().fontSize = 40;

        GameObject back = CreateButton("BackButton", settingsPanel.transform, "Back", -220f);
        RectTransform backRT = back.GetComponent<RectTransform>();
        backRT.anchorMin = new Vector2(0.5f, 0.3f);
        backRT.anchorMax = new Vector2(0.5f, 0.3f);
        backRT.anchoredPosition = Vector2.zero;

        Set(controller, "mainPanel", mainPanel);
        Set(controller, "settingsPanel", settingsPanel);
        Set(controller, "continueButton", continueBtn);
        Set(controller, "gameSceneName", Level1Builder.SceneName);

        // Without an EventSystem no button in this scene can ever receive a click,
        // so the menu would build successfully and still be completely inert.
        InputActionAsset uiActions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(DefaultActionsPath);
        if (uiActions != null)
        {
            GameObject eventSystemGO = Empty(EventSystemName, null, Vector3.zero);
            EventSystem eventSystem = eventSystemGO.AddComponent<EventSystem>();
            InputSystemUIInputModule uiModule = eventSystemGO.AddComponent<InputSystemUIInputModule>();
            uiModule.actionsAsset = uiActions;
        }
        else
        {
            Debug.LogError($"[VerticalSliceBuilder] Missing '{DefaultActionsPath}'; the main menu " +
                           "was built without a working UI input module.");
        }

        // These MUST be persistent listeners. UnityEvent.AddListener only mutates the
        // runtime invocation list, so editor-time wiring would be lost on save.
        // Binding controller.Play to a UnityAction lets UnityEventTools serialize the
        // delegate's Target + Method, which is what makes the call persistent.
        UnityEventTools.AddPersistentListener(play.GetComponent<Button>().onClick, new UnityAction(controller.Play));
        UnityEventTools.AddPersistentListener(settings.GetComponent<Button>().onClick, new UnityAction(controller.OpenSettings));
        UnityEventTools.AddPersistentListener(quit.GetComponent<Button>().onClick, new UnityAction(controller.Quit));
        UnityEventTools.AddPersistentListener(continueBtn.GetComponent<Button>().onClick, new UnityAction(controller.Continue));
        UnityEventTools.AddPersistentListener(back.GetComponent<Button>().onClick, new UnityAction(controller.CloseSettings));

        ApplyAll();

        EditorSceneManager.SaveScene(scene, path);
        AssetDatabase.Refresh();

        Debug.Log($"Main menu scene created at {path}.");
    }

    private static GameObject CreateButton(string name, Transform parent, string label, float yOffset)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);

        Image image = go.GetComponent<Image>();
        image.color = new Color(0.25f, 0.22f, 0.2f, 0.95f);

        Button button = go.AddComponent<Button>();
        button.targetGraphic = image;

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(420f, 70f);
        rt.anchoredPosition = new Vector2(0f, yOffset);

        GameObject text = CreateLabel($"{name}_Label", go.transform, label);
        RectTransform textRT = text.GetComponent<RectTransform>();
        textRT.anchorMin = Vector2.zero;
        textRT.anchorMax = Vector2.one;
        textRT.offsetMin = Vector2.zero;
        textRT.offsetMax = Vector2.zero;
        text.GetComponent<Text>().fontSize = 32;

        return go;
    }

    private static GameObject CreateLabel(string name, Transform parent, string text)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
        go.transform.SetParent(parent, false);

        Text t = go.AddComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.text = text;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = Color.white;
        t.fontSize = 48;

        return go;
    }

    internal static void AddScenesToBuildSettings()
    {
        List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>();
        scenes.Add(new EditorBuildSettingsScene($"{ScenesFolder}/{MainMenuSceneName}.unity", true));
        scenes.Add(new EditorBuildSettingsScene(Level1Builder.ScenePath, true));
        scenes.Add(new EditorBuildSettingsScene($"Assets/Scenes/{GameplaySceneName}.unity", true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    // ==================================================================
    // NAVMESH
    // ==================================================================

    private static void BakeNavMesh()
    {
        NavMeshSurface surface = UnityEngine.Object.FindFirstObjectByType<NavMeshSurface>();
        if (surface == null)
        {
            Debug.LogError("No NavMeshSurface in the open scene. NavMesh not baked.");
            return;
        }

        Undo.RecordObject(surface, "Bake NavMesh");
        surface.BuildNavMesh();
        Debug.Log($"[VerticalSliceBuilder] mode after bake = {EditorSettings.serializationMode}; " +
                  $"navMeshData null={surface.navMeshData == null}; " +
                  $"path='{AssetDatabase.GetAssetPath(surface.navMeshData)}'; " +
                  $"scenePath='{surface.gameObject.scene.path}'");

        if (!ExternalizeNavMeshData(surface))
            Debug.LogError("[VerticalSliceBuilder] Could not externalize NavMeshData; " +
                           "the scene will be saved as BINARY and will not be diffable.");

        EditorUtility.SetDirty(surface);
        Debug.Log($"NavMesh baked from '{surface.name}'.");
    }

    /// <summary>
    /// Unity 6 embeds freshly baked NavMeshData inside the scene, and a scene
    /// containing embedded NavMeshData is serialised as binary even when
    /// EditorSettings.serializationMode is ForceText. Moving the data to an external
    /// .asset keeps TinyWizard.unity reviewable as YAML, which this project requires
    /// because the scene is edited directly.
    ///
    /// Returns true when the surface ends up pointing at an external asset.
    /// </summary>
    private static bool ExternalizeNavMeshData(NavMeshSurface surface)
    {
        const string folder = "Assets/Scenes/TinyWizard";
        const string assetName = "NavMesh-Floor";
        const string assetPath = folder + "/" + assetName + ".asset";

        NavMeshData baked = surface.navMeshData;
        if (baked == null)
        {
            Debug.LogError("[VerticalSliceBuilder] Bake produced no NavMeshData.");
            return false;
        }

        // Already external (for example the committed scene, never re-baked).
        if (!string.IsNullOrEmpty(AssetDatabase.GetAssetPath(baked)))
            return true;

        try
        {
            EnsureFolder(folder);

            // Copy out of the scene before removing the embedded object, otherwise
            // the data is destroyed along with it.
            NavMeshData copy = Object.Instantiate(baked);
            copy.name = assetName;

            Object.DestroyImmediate(baked, true);
            surface.navMeshData = null;

            AssetDatabase.DeleteAsset(assetPath);
            AssetDatabase.CreateAsset(copy, assetPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            NavMeshData reloaded = AssetDatabase.LoadAssetAtPath<NavMeshData>(assetPath);
            if (reloaded == null)
            {
                Debug.LogError($"[VerticalSliceBuilder] {assetPath} did not load after create.");
                return false;
            }

            SerializedObject so = new SerializedObject(surface);
            SerializedProperty data = so.FindProperty("m_NavMeshData");
            if (data != null)
            {
                data.objectReferenceValue = reloaded;
                so.ApplyModifiedProperties();
            }
            else
            {
                surface.navMeshData = reloaded;
            }

            Debug.Log($"[VerticalSliceBuilder] NavMeshData externalized to '{assetPath}'.");
            return true;
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"[VerticalSliceBuilder] ExternalizeNavMeshData failed: {ex.Message}");
            return false;
        }
    }

    private static void SaveActiveScene()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.IsValid() && !string.IsNullOrEmpty(scene.path))
        {
            Debug.Log($"[VerticalSliceBuilder] Saving '{scene.path}' (mode={EditorSettings.serializationMode}).");
            EditorSceneManager.SaveScene(scene);
        }
    }

    /// <summary>
    /// Creating the main menu switches to a new scene. Bring the gameplay scene
    /// back so the workflow ends with Play ready to test.
    /// </summary>
    private static void ReopenGameplayScene()
    {
        if (!File.Exists(GameplayScenePath)) return;
        if (SceneManager.GetActiveScene().path == GameplayScenePath) return;

        // The interactive "save changes?" prompt cannot appear in batch mode, so
        // scenes are saved unconditionally there.
        if (!Application.isBatchMode &&
            !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        EditorSceneManager.OpenScene(GameplayScenePath);
    }

    /// <summary>
    /// Guarantees the gameplay scene is the active scene. Returns false only if the
    /// scene file is missing or Unity refuses to open it.
    /// </summary>
    private static bool EnsureGameplaySceneOpen()
    {
        if (!File.Exists(GameplayScenePath))
        {
            Debug.LogError($"[VerticalSliceBuilder] Missing gameplay scene: {GameplayScenePath}");
            return false;
        }

        if (SceneManager.GetActiveScene().path == GameplayScenePath)
            return true;

        // In batch mode there is no one to answer a save prompt, so save open scenes
        // unconditionally. In the editor, respect the user's choice.
        if (!Application.isBatchMode)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return false;
        }
        else
        {
            EditorSceneManager.SaveOpenScenes();
        }

        EditorSceneManager.OpenScene(GameplayScenePath);
        return SceneManager.GetActiveScene().path == GameplayScenePath;
    }

    // ==================================================================
    // HELPERS
    // ==================================================================

    private static void EnsureFolder(string assetFolder)
    {
        if (AssetDatabase.IsValidFolder(assetFolder)) return;

        string[] parts = assetFolder.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = $"{current}/{parts[i]}";
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    private static void RemoveIfExists(string objectName)
    {
        GameObject existing = GameObject.Find(objectName);
        while (existing != null)
        {
            Object.DestroyImmediate(existing);
            existing = GameObject.Find(objectName);
        }
    }

    private static GameObject Empty(string name, Transform parent, Vector3 localPosition)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        return go;
    }

    /// <summary>
    /// Creates a primitive. Colliders are stripped by default so visual details
    /// (eyes, legs, wings) do not add stray physics shapes to the object; pass
    /// <paramref name="keepCollider"/> for anything the player must stand on or
    /// trigger.
    /// </summary>
    private static GameObject Primitive(PrimitiveType type, string name, Transform parent,
        Vector3 localPosition, Vector3 localScale, Material material, bool keepCollider = false)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localScale = localScale;

        if (material != null)
        {
            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null) renderer.sharedMaterial = material;
        }

        if (!keepCollider)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider != null) Object.DestroyImmediate(collider);
        }

        return go;
    }

    private static void Stretch(GameObject go)
    {
        RectTransform rt = go.GetComponent<RectTransform>();
        if (rt == null) return;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static Material GetOrCreateMaterial(string name, Color color)
    {
        string path = $"{MaterialFolder}/{name}.mat";
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        Material mat = new Material(shader) { color = color };
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private static void Set(Object target, string propertyPath, object value)
    {
        if (target == null)
        {
            Debug.LogError($"Cannot set '{propertyPath}' on a null target.");
            return;
        }

        if (!SerializedCache.TryGetValue(target, out SerializedObject so))
        {
            so = new SerializedObject(target);
            SerializedCache[target] = so;
        }

        SerializedProperty prop = so.FindProperty(propertyPath);
        if (prop == null)
        {
            Debug.LogError($"'{target.GetType().Name}' has no serialized field '{propertyPath}'.");
            return;
        }

        switch (value)
        {
            case bool v: prop.boolValue = v; break;
            case int v: prop.intValue = v; break;
            case float v: prop.floatValue = v; break;
            case string v: prop.stringValue = v; break;
            case Color v: prop.colorValue = v; break;
            case Object[] v:
                prop.arraySize = v.Length;
                for (int i = 0; i < v.Length; i++)
                    prop.GetArrayElementAtIndex(i).objectReferenceValue = v[i];
                break;
            case Object v: prop.objectReferenceValue = v; break;
            default:
                Debug.LogError($"Unsupported value type for '{target.GetType().Name}.{propertyPath}'.");
                break;
        }
    }

    private static void ApplyAll()
    {
        foreach (KeyValuePair<Object, SerializedObject> pair in SerializedCache)
        {
            if (pair.Key == null) continue;
            pair.Value.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pair.Key);
        }
        SerializedCache.Clear();
    }
}
