using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Read-only verification of the assets produced by VerticalSliceBuilder.
///
/// This intentionally inspects the real serialized data on disk (loads prefabs and
/// opens scenes) rather than re-deriving values from the builder source, so that a
/// builder bug cannot hide behind a matching expectation.
///
/// Menu:      Tiny Wizard/Verify Vertical Slice
/// Headless:  -executeMethod VerticalSliceInspector.RunAll
/// </summary>
public static class VerticalSliceInspector
{
    private const string GameplayScene = "Assets/Scenes/TinyWizard.unity";
    private const string MenuScene = "Assets/Scenes/MainMenu.unity";
    private const string PrefabFolder = "Assets/Prefabs/Enemies";

    // Must match the names VerticalSliceBuilder.RebuildPlayerControlsAndCamera uses.
    private const string CameraRigName = "Main Camera Rig";
    private const string CameraPivotName = "CameraPivot";
    private const string CameraTargetName = "CameraTarget";

    // Baked TinyAgent values. Enemies must match these or the agent is not on the
    // NavMesh, which is the single most common silent failure in this project.
    private const int TinyAgentTypeId = -334000983;
    private const float TinyAgentRadius = 0.15f;
    private const float TinyAgentHeight = 0.3f;

    private static int _pass;
    private static int _fail;
    private static readonly StringBuilder Report = new StringBuilder();

    [MenuItem("Tiny Wizard/Verify Vertical Slice", priority = 40)]
    public static void RunAll()
    {
        _pass = 0;
        _fail = 0;
        Report.Length = 0;

        Report.AppendLine("=== VERTICAL SLICE VERIFICATION ===");

        CheckPrefab("Cockroach", 40, 8, expectedUseAnimEvents: false);
        CheckPrefab("Spider", 55, 12, expectedUseAnimEvents: true);
        CheckPrefab("Fly", 30, 10, expectedUseAnimEvents: true);

        CheckGameplayScene();
        CheckMainMenuScene();
        CheckUiInputAndCamera();
        CheckArchitectureRules();
        CheckBuildSettings();

        Report.AppendLine("=== RESULT ===");
        Report.AppendLine($"PASS: {_pass}    FAIL: {_fail}");

        if (Application.isBatchMode)
            Debug.Log(Report.ToString());
        else
            Debug.Log(Report.ToString());

        if (Application.isBatchMode)
            EditorApplication.Exit(_fail == 0 ? 0 : 1);
    }

    // -----------------------------------------------------------------
    // PREFABS
    // -----------------------------------------------------------------

    private static void CheckPrefab(string name, int expectedHP, int expectedDamage, bool expectedUseAnimEvents)
    {
        Section($"PREFAB {name}");
        string path = $"{PrefabFolder}/{name}.prefab";

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            Check($"{name}: prefab exists at {path}", false, "not found");
            return;
        }

        // ---- required components ----
        CheckRef($"{name}: EnemyBase", prefab.GetComponent<EnemyBase>());
        CheckRef($"{name}: EnemyHealth", prefab.GetComponent<EnemyHealth>());
        CheckRef($"{name}: EnemyAttack", prefab.GetComponent<EnemyAttack>());
        CheckRef($"{name}: NavMeshAgent", prefab.GetComponent<NavMeshAgent>());
        CheckRef($"{name}: CapsuleCollider", prefab.GetComponent<CapsuleCollider>());

        // ---- NavMeshAgent must match the baked TinyAgent ----
        NavMeshAgent agent = prefab.GetComponent<NavMeshAgent>();
        if (agent != null)
        {
            Check($"{name}: agentTypeID == TinyAgent",
                agent.agentTypeID == TinyAgentTypeId, $"got {agent.agentTypeID}, want {TinyAgentTypeId}");
            Check($"{name}: agent radius == {TinyAgentRadius}",
                Mathf.Approximately(agent.radius, TinyAgentRadius), $"got {agent.radius}");
            Check($"{name}: agent height == {TinyAgentHeight}",
                Mathf.Approximately(agent.height, TinyAgentHeight), $"got {agent.height}");

            // The agent must not be TALLER than its body, or it can path under
            // geometry its own mesh collides with. Taller is fine: the visual body
            // is deliberately larger than the tiny navigation footprint.
            Check($"{name}: agent is not taller than its capsule",
                agent.height <= prefab.GetComponent<CapsuleCollider>().height + 0.001f,
                $"agent {agent.height} vs capsule {prefab.GetComponent<CapsuleCollider>().height}");
        }

        // ---- no Animator (CONTRIBUTING.md: attacks are script driven) ----
        Check($"{name}: no Animator (attacks are script driven)",
            prefab.GetComponent<Animator>() == null, "Animator present");

        // ---- health / damage ----
        EnemyHealth health = prefab.GetComponent<EnemyHealth>();
        if (health != null)
        {
            Check($"{name}: maxHealth == {expectedHP}",
                health.MaxHealth == expectedHP, $"got {health.MaxHealth}");
        }

        // ---- attack timing must be able to end without animation events ----
        EnemyAttack attack = prefab.GetComponent<EnemyAttack>();
        if (attack != null)
        {
            SerializedObject so = new SerializedObject(attack);
            CheckProp($"{name}: maxAttackDuration > 0 (fallback exit)", so, "maxAttackDuration", p => p.floatValue > 0f, p => p.floatValue);
            CheckProp($"{name}: useAnimationEvents == {expectedUseAnimEvents}", so, "useAnimationEvents", p => p.boolValue == expectedUseAnimEvents, p => p.boolValue);
        }

        // ---- patrol must be local to the prefab so the agent never paths off ----
        Transform patrolPoints = prefab.transform.Find("PatrolPoints");
        Check($"{name}: PatrolPoints root exists", patrolPoints != null, "not found");
        if (patrolPoints != null)
            Check($"{name}: has >= 2 patrol points",
                patrolPoints.childCount >= 2, $"got {patrolPoints.childCount}");

        // ---- exactly one VFX handler, wired ----
        EnemyVFXHandler[] vfx = prefab.GetComponents<EnemyVFXHandler>();
        Check($"{name}: exactly one EnemyVFXHandler", vfx.Length == 1, $"got {vfx.Length}");

        // ---- visual renderer exists and uses a generated material ----
        Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
        Check($"{name}: has a visual renderer", renderers.Length > 0, "none");
        if (renderers.Length > 0)
        {
            Material m = renderers[0].sharedMaterial;
            Check($"{name}: visual has a material", m != null, "null");
            if (m != null)
                Check($"{name}: material is under Assets/Materials/Generated",
                    AssetDatabase.GetAssetPath(m).Contains("Materials/Generated"),
                    AssetDatabase.GetAssetPath(m));
        }
    }

    // -----------------------------------------------------------------
    // GAMEPLAY SCENE
    // -----------------------------------------------------------------

    private static void CheckGameplayScene()
    {
        Section("SCENE TinyWizard.unity");

        Scene scene = EditorSceneManager.OpenScene(GameplayScene, OpenSceneMode.Single);
        Check("gameplay scene loaded", scene.IsValid() && scene.name == "TinyWizard", scene.name);

        CheckRef("scene: Encounter root", FindInScene("Encounter"));
        CheckRef("scene: BreadSlice_Step", FindInScene("BreadSlice_Step"));
        CheckRef("scene: LevelGoal", FindInScene("LevelGoal"));

        // WinCanvas ships inactive on purpose, so it must be searched with a scan
        // that includes inactive objects. GameObject.Find would always miss it.
        GameObject win = FindInScene("WinCanvas");
        CheckRef("scene: WinCanvas exists (may be inactive)", win);
        Check("scene: strays removed (CockroachEnemy)", FindInScene("CockroachEnemy") == null, "still present");
        if (win != null)
            Check("WinCanvas starts inactive", !win.activeSelf, $"activeSelf={win.activeSelf}");

        // LevelGoal needs the canvas + a next scene to be functional.
        LevelGoal goal = Object.FindFirstObjectByType<LevelGoal>();
        CheckRef("LevelGoal component present", goal);
        if (goal != null)
        {
            SerializedObject so = new SerializedObject(goal);
            Check("LevelGoal references a win canvas",
                so.FindProperty("winCanvas").objectReferenceValue != null, "null");
            Check("LevelGoal next scene is MainMenu",
                so.FindProperty("nextSceneName").stringValue == "MainMenu",
                so.FindProperty("nextSceneName").stringValue);
        }

        // Spawner configuration.
        EnemySpawner spawner = Object.FindFirstObjectByType<EnemySpawner>();
        CheckRef("EnemySpawner present", spawner);
        if (spawner != null)
        {
            SerializedObject so = new SerializedObject(spawner);
            SerializedProperty prefabs = so.FindProperty("enemyPrefabs");
            SerializedProperty points = so.FindProperty("spawnPoints");
            Check("spawner: 3 enemy prefabs", prefabs.arraySize == 3, $"got {prefabs.arraySize}");
            Check("spawner: 5 spawn points", points.arraySize == 5, $"got {points.arraySize}");
            Check("spawner: maxWaves == 2", so.FindProperty("maxWaves").intValue == 2,
                $"got {so.FindProperty("maxWaves").intValue}");

            bool allAssigned = true;
            for (int i = 0; i < prefabs.arraySize; i++)
                if (prefabs.GetArrayElementAtIndex(i).objectReferenceValue == null) allAssigned = false;
            for (int i = 0; i < points.arraySize; i++)
                if (points.GetArrayElementAtIndex(i).objectReferenceValue == null) allAssigned = false;
            Check("spawner: all prefab + point slots assigned", allAssigned, "a slot is null");
        }

        // Collectibles.
        CheckRef("encounter: health collectible", FindInScene("Collectible_Health"));
        CheckRef("encounter: mana collectible", FindInScene("Collectible_Mana"));

        // Player start placement.
        GameObject player = FindInScene("Player");
        CheckRef("Player present", player);
        if (player != null)
        {
            Vector3 p = player.transform.position;
            Check("player starts at encounter start",
                Mathf.Abs(p.x) < 0.01f && Mathf.Abs(p.z - 18f) < 0.01f, $"pos={p}");
        }

        // Player references that were previously mis-wired.
        PlayerController pc = Object.FindFirstObjectByType<PlayerController>();
        if (pc != null)
        {
            SerializedObject so = new SerializedObject(pc);
            Check("PlayerController.animator assigned",
                so.FindProperty("animator").objectReferenceValue != null, "null");
            Check("PlayerController.cameraTransform assigned",
                so.FindProperty("cameraTransform").objectReferenceValue != null, "null");
        }

        // SpellManager must actually consume mana.
        SpellManager sm = Object.FindFirstObjectByType<SpellManager>();
        if (sm != null)
        {
            SerializedObject so = new SerializedObject(sm);
            Check("SpellManager.useMana enabled",
                so.FindProperty("useMana").boolValue, "disabled");
        }

        // ManaUI wiring.
        ManaUI manaUI = Object.FindFirstObjectByType<ManaUI>();
        if (manaUI != null)
        {
            SerializedObject so = new SerializedObject(manaUI);
            Check("ManaUI.spellIcon assigned",
                so.FindProperty("spellIcon").objectReferenceValue != null, "null");
            Check("ManaUI.spellNameText assigned",
                so.FindProperty("spellNameText").objectReferenceValue != null, "null");
        }
        CheckRef("crosshair present", Object.FindFirstObjectByType<CrosshairUI>());
        SpellManager loadout = Object.FindFirstObjectByType<SpellManager>();
        Check("three spells equipped", loadout != null && loadout.SpellCount == 3
            && loadout.GetComponentsInChildren<SpellBase>().Length == 3, $"got {(loadout != null ? loadout.SpellCount : 0)}");

        // Placeholder sounds and effects from FeedbackBuilder.
        foreach (SpellBase spell in Object.FindObjectsByType<SpellBase>(FindObjectsSortMode.None))
            foreach (string field in new[] { "castVFX", "impactVFX", "castSFX", "impactSFX" })
                CheckRef($"{spell.name}.{field} assigned", new SerializedObject(spell).FindProperty(field).objectReferenceValue);
        foreach (Collectible orb in Object.FindObjectsByType<Collectible>(FindObjectsSortMode.None))
            CheckRef($"{orb.name}.pickupSFX assigned", new SerializedObject(orb).FindProperty("pickupSFX").objectReferenceValue);
        FootstepAudio steps = Object.FindFirstObjectByType<FootstepAudio>();
        Check("footstep clips assigned",
            steps != null && new SerializedObject(steps).FindProperty("defaultSounds.footstepClips").arraySize > 0, "none");

        Check("exactly one ManaUI", Object.FindObjectsByType<ManaUI>(FindObjectsSortMode.None).Length == 1,
            $"got {Object.FindObjectsByType<ManaUI>(FindObjectsSortMode.None).Length}");

        // NavMesh must exist and cover the encounter area.
        NavMeshSurface surface = Object.FindFirstObjectByType<NavMeshSurface>();
        CheckRef("NavMeshSurface present", surface);
        if (surface != null)
        {
            Check("NavMeshSurface has baked data",
                surface.navMeshData != null, "navMeshData is null");
        }

        // The traversal step must be reachable by NavMesh agents, otherwise enemies
        // spawned on it cannot path and the goal area is unreachable for them.
        NavMeshHit stepHit;
        bool onStep = NavMesh.SamplePosition(new Vector3(0f, 0.7f, 8.5f), out stepHit, 1f, NavMesh.AllAreas);
        Check("BreadSlice_Step is walkable on the NavMesh", onStep, "no navmesh within 1m of the step top");
        if (onStep)
            Check("step navmesh is at step height", stepHit.position.y > 0.5f, $"y={stepHit.position.y}");
    }

    /// <summary>
    /// Finds a GameObject by name anywhere in the active scene, including inactive
    /// objects. GameObject.Find only sees active objects, which produced false
    /// negatives for objects that ship hidden (WinCanvas, ContinueButton, BackButton).
    /// </summary>
    private static GameObject FindInScene(string name)
    {
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            foreach (Transform t in all)
                if (t.name == name) return t.gameObject;
        }
        return null;
    }

    // -----------------------------------------------------------------
    // MAIN MENU
    // -----------------------------------------------------------------

    private static void CheckMainMenuScene()
    {
        Section("SCENE MainMenu.unity");

        Scene scene = EditorSceneManager.OpenScene(MenuScene, OpenSceneMode.Single);
        Check("menu scene loaded", scene.IsValid() && scene.name == "MainMenu", scene.name);

        MainMenuController controller = Object.FindFirstObjectByType<MainMenuController>();
        CheckRef("MainMenuController present", controller);
        if (controller != null)
        {
            SerializedObject so = new SerializedObject(controller);
            Check("controller.mainPanel assigned", so.FindProperty("mainPanel").objectReferenceValue != null, "null");
            Check("controller.settingsPanel assigned", so.FindProperty("settingsPanel").objectReferenceValue != null, "null");
            Check("controller.continueButton assigned", so.FindProperty("continueButton").objectReferenceValue != null, "null");
            Check("controller.gameSceneName == Level1",
                so.FindProperty("gameSceneName").stringValue == "Level1",
                so.FindProperty("gameSceneName").stringValue);
        }

        // Every button must carry a *persistent* listener aimed at the controller.
        // A runtime-only AddListener would survive in memory and vanish on reload.
        Button[] buttons = Resources.FindObjectsOfTypeAll<Button>();
        Check("menu has 5 buttons (incl. inactive)", buttons.Length == 5, $"got {buttons.Length}");

        foreach (Button b in buttons)
        {
            int persistent = b.onClick.GetPersistentEventCount();
            Check($"button {b.name}: has persistent listener(s)", persistent > 0, "none");

            bool targetsController = false;
            for (int i = 0; i < persistent; i++)
            {
                Object target = b.onClick.GetPersistentTarget(i);
                if (target == controller) targetsController = true;
            }
            Check($"button {b.name}: listener targets MainMenuController",
                targetsController, "no persistent target is the controller");
        }
    }

    // -----------------------------------------------------------------
    // UI INPUT + CAMERA WIRING
    // -----------------------------------------------------------------

    /// <summary>
    /// Verifies the full control chain is present AND wired:
    ///
    ///     InputSystem_Actions.inputactions -> PlayerInputRouter -> PlayerController
    ///                                     -> ThirdPersonCamera -> CameraShake
    ///
    /// These checks exist because their absence is silent. Every link in that chain
    /// is a serialized reference, and the runtime scripts deliberately refuse to
    /// search the scene for a missing one, so an unwired reference means the game is
    /// unplayable while looking perfectly healthy in the hierarchy.
    /// </summary>
    private static void CheckUiInputAndCamera()
    {
        const string defaultActionsPath = "Assets/InputSystem_Actions.inputactions";

        Section("UI INPUT TinyWizard.unity");
        EditorSceneManager.OpenScene(GameplayScene, OpenSceneMode.Single);
        CheckEventSystem(defaultActionsPath);

        Section("UI INPUT MainMenu.unity");
        EditorSceneManager.OpenScene(MenuScene, OpenSceneMode.Single);
        CheckEventSystem(defaultActionsPath);

        Section("PLAYER CONTROLS + CAMERA TinyWizard.unity");
        EditorSceneManager.OpenScene(GameplayScene, OpenSceneMode.Single);

        GameObject player = GameObject.FindWithTag("Player");
        CheckRef("object tagged 'Player'", player);
        if (player == null) return;

        CheckNoMissingScripts(player, "Player");

        // --- the retired system must be gone ---
        Check("no PlayerInputHandler component on Player",
            player.GetComponent("PlayerInputHandler") == null, "still present");

        // --- router ---
        PlayerInputRouter router = player.GetComponent<PlayerInputRouter>();
        CheckRef("PlayerInputRouter on Player", router);
        if (router != null)
        {
            SerializedObject so = new SerializedObject(router);
            CheckProp("router.playerInput assigned", so, "playerInput",
                p => p.objectReferenceValue != null, p => p.objectReferenceValue);
        }

        // --- player input + shared actions asset ---
        PlayerInput playerInput = player.GetComponent<PlayerInput>();
        CheckRef("PlayerInput present", playerInput);
        if (playerInput != null)
        {
            CheckRef("PlayerInput.actions assigned", playerInput.actions);
            Check("PlayerInput uses InputSystem_Actions",
                playerInput.actions != null && playerInput.actions.name == "InputSystem_Actions",
                playerInput.actions != null ? playerInput.actions.name : "null");
            Check("PlayerInput.defaultActionMap == Player",
                playerInput.defaultActionMap == "Player", playerInput.defaultActionMap);
            Check("PlayerInput does not message the router",
                playerInput.notificationBehavior == PlayerNotifications.InvokeCSharpEvents,
                playerInput.notificationBehavior.ToString());
            Check("PlayerInput.enabled", playerInput.enabled, playerInput.enabled.ToString());

            if (playerInput.actions != null)
            {
                string assetPath = AssetDatabase.GetAssetPath(playerInput.actions);
                Check("gameplay actions asset path", assetPath == defaultActionsPath, assetPath);

                // The UI map shares this asset, so damaging it breaks every button.
                Check("UI action map preserved in the same asset",
                    playerInput.actions.FindActionMap("UI", throwIfNotFound: false) != null, "missing");

                CheckPlayerActionMap(playerInput.actions);
            }
        }

        // --- camera rig hierarchy ---
        GameObject rig = GameObject.Find(CameraRigName);
        CheckRef($"'{CameraRigName}' exists", rig);

        Transform pivot = GameObject.Find(CameraPivotName)?.transform;
        CheckRef($"'{CameraPivotName}' exists", pivot);
        if (pivot != null && rig != null)
            Check("CameraPivot is a child of the rig", pivot.parent == rig.transform,
                pivot.parent != null ? pivot.parent.name : "null");

        Transform cameraTarget = null;
        foreach (Transform child in player.transform)
        {
            if (child.name == CameraTargetName) cameraTarget = child;
        }
        CheckRef($"Player has a '{CameraTargetName}' child", cameraTarget);

        // --- camera components ---
        ThirdPersonCamera follow = Object.FindFirstObjectByType<ThirdPersonCamera>();
        CheckRef("ThirdPersonCamera present", follow);
        if (follow != null)
        {
            SerializedObject so = new SerializedObject(follow);
            CheckProp("camera.target assigned", so, "target",
                p => p.objectReferenceValue != null, p => p.objectReferenceValue);
            CheckProp("camera.cameraPivot assigned", so, "cameraPivot",
                p => p.objectReferenceValue != null, p => p.objectReferenceValue);
            CheckProp("camera.input assigned", so, "input",
                p => p.objectReferenceValue != null, p => p.objectReferenceValue);

            if (pivot != null)
                Check("camera is parented to the pivot",
                    follow.transform.parent == pivot,
                    follow.transform.parent != null ? follow.transform.parent.name : "null");

            Camera cam = follow.GetComponent<Camera>();
            CheckRef("follow camera has a Camera", cam);
            if (cam != null)
                CheckRef("follow camera has an AudioListener", cam.GetComponent<AudioListener>());
        }

        // --- shake ---
        CameraShake shake = Object.FindFirstObjectByType<CameraShake>();
        CheckRef("CameraShake present", shake);
        if (shake != null)
        {
            Check("CameraShake is a sibling of ThirdPersonCamera",
                follow != null && shake.gameObject == follow.gameObject, shake.gameObject.name);

            SerializedObject so = new SerializedObject(shake);
            CheckProp("shake.thirdPersonCamera assigned", so, "thirdPersonCamera",
                p => p.objectReferenceValue != null, p => p.objectReferenceValue);
        }

        // --- player controller ---
        PlayerController controller = player.GetComponent<PlayerController>();
        CheckRef("PlayerController present", controller);
        if (controller != null)
        {
            SerializedObject so = new SerializedObject(controller);
            CheckProp("controller.rb assigned", so, "rb",
                p => p.objectReferenceValue != null, p => p.objectReferenceValue);
            CheckProp("controller.groundChecker assigned", so, "groundChecker",
                p => p.objectReferenceValue != null, p => p.objectReferenceValue);
            CheckProp("controller.input assigned", so, "input",
                p => p.objectReferenceValue != null, p => p.objectReferenceValue);

            // The movement basis must be the pivot. Pointing it at the camera makes
            // the player walk into the floor when looking down.
            SerializedProperty basis = so.FindProperty("cameraTransform");
            CheckProp("controller.cameraTransform assigned", so, "cameraTransform",
                p => p.objectReferenceValue != null, p => p.objectReferenceValue);
            if (basis != null && pivot != null && basis.objectReferenceValue != null)
            {
                Transform assigned = basis.objectReferenceValue as Transform;
                Check("controller movement basis is the CameraPivot, not the camera",
                    assigned == pivot, assigned != null ? assigned.name : "null");
            }
        }

        CheckConsumerWiring(player, pivot);
    }

    /// <summary>
    /// Every required gameplay action must exist in the Player map AND have at least
    /// one binding. An action with zero bindings parses fine and then silently does
    /// nothing, which is the hardest version of this bug to notice by playing.
    /// </summary>
    private static void CheckPlayerActionMap(InputActionAsset actions)
    {
        InputActionMap player = actions.FindActionMap("Player", throwIfNotFound: false);
        Check("Player action map exists", player != null, "missing");
        if (player == null) return;

        string[] required =
        {
            "Move", "Look", "Zoom", "Jump", "Sprint", "Interact",
            "CastSpell", "Pause", "SpellSlot1", "SpellSlot2", "SpellSlot3",
        };

        foreach (string action in required)
        {
            InputAction found = player.FindAction(action, throwIfNotFound: false);
            Check($"action '{action}' exists in Player map", found != null, "missing");
            if (found == null) continue;
            Check($"action '{action}' has a binding", found.bindings.Count > 0, "0 bindings");
        }

        // Move must be a Vector2 fed by a 2D composite, otherwise diagonal speed
        // differs from cardinal speed.
        InputAction move = player.FindAction("Move", throwIfNotFound: false);
        if (move != null)
        {
            Check("Move is a Vector2", move.expectedControlType == "Vector2", move.expectedControlType);

            bool hasComposite = false;
            foreach (InputBinding binding in move.bindings)
            {
                if (binding.isComposite) hasComposite = true;
            }
            Check("Move has a 2D composite", hasComposite, "no composite");
        }
    }

    /// <summary>
    /// Consumers read intent from the router, so each one holding a null router means
    /// that whole feature is inert: no interaction, no spells, no pause, no tutorial.
    /// </summary>
    private static void CheckConsumerWiring(GameObject player, Transform pivot)
    {
        SpellManager spells = player.GetComponent<SpellManager>();
        if (spells != null)
        {
            SerializedObject so = new SerializedObject(spells);
            CheckProp("SpellManager.input assigned", so, "input",
                p => p.objectReferenceValue != null, p => p.objectReferenceValue);
            CheckProp("SpellManager.castOrigin assigned", so, "castOrigin",
                p => p.objectReferenceValue != null, p => p.objectReferenceValue);
            CheckProp("SpellManager.castDirectionSource assigned", so, "castDirectionSource",
                p => p.objectReferenceValue != null, p => p.objectReferenceValue);
        }

        InteractionController interaction = player.GetComponent<InteractionController>();
        if (interaction != null)
        {
            SerializedObject so = new SerializedObject(interaction);
            CheckProp("InteractionController.input assigned", so, "input",
                p => p.objectReferenceValue != null, p => p.objectReferenceValue);
        }

        PauseManager pause = Object.FindFirstObjectByType<PauseManager>();
        CheckRef("PauseManager present", pause);
        if (pause != null)
        {
            CheckRef("PauseManager.pauseCanvas assigned", pause.pauseCanvas);
            SerializedObject so = new SerializedObject(pause);
            CheckProp("PauseManager.input assigned", so, "input",
                p => p.objectReferenceValue != null, p => p.objectReferenceValue);
        }

        TutorialManager tutorial = Object.FindFirstObjectByType<TutorialManager>();
        if (tutorial != null)
        {
            SerializedObject so = new SerializedObject(tutorial);
            CheckProp("TutorialManager.input assigned", so, "input",
                p => p.objectReferenceValue != null, p => p.objectReferenceValue);
        }
    }

    /// <summary>
    /// A null entry in GetComponents is a script whose asset was deleted. Those
    /// render as nothing at all in the hierarchy, so they are easy to miss.
    /// </summary>
    private static void CheckNoMissingScripts(GameObject target, string label)
    {
        int missing = 0;
        foreach (Component component in target.GetComponents<Component>())
        {
            if (component == null) missing++;
        }

        Check($"no missing scripts on {label}", missing == 0, $"{missing} missing");
    }

    // -----------------------------------------------------------------
    // ARCHITECTURE RULES (source scan)
    // -----------------------------------------------------------------

    /// <summary>
    /// Scans runtime gameplay source for the patterns the architecture forbids.
    ///
    /// These are checked in source rather than trusted, because every one of them
    /// compiles and runs fine: <c>Input.GetAxis</c> quietly returns nothing under
    /// activeInputHandler = 1, and a scene-wide <c>GameObject.Find</c> quietly wires
    /// the wrong object in a scene that contains two of something. Both produce a
    /// game that looks correct in the editor and is broken in a build, so a source
    /// scan is the only check that catches them before they ship.
    ///
    /// Scope matters here. The strict rule set applies only to the systems this
    /// rewrite owns - player control, camera, input, pause/cursor and the input-facing
    /// consumers. Several other systems still contain scene-wide searches
    /// (SaveManager, HealthUI, ManaUI, Collectible, LevelGoal, the enemy base); those
    /// are pre-existing, belong to other work, and are tracked separately rather than
    /// silently "fixed" here. Enforcing the full rule set project-wide would fail on
    /// code nobody asked this change to touch.
    ///
    /// Two rules are enforced project-wide because they have no legitimate runtime use
    /// anywhere in the project and no current violations: the legacy <c>Input</c> API,
    /// and direct <c>Cursor</c> mutation outside <c>CursorController</c>.
    /// </summary>
    private static void CheckArchitectureRules()
    {
        Section("ARCHITECTURE RULES (runtime source scan)");

        // Files this rewrite is responsible for.
        var owned = new List<string>
        {
            "Assets/Scripts/Player/",
            "Assets/Scripts/Camera/",
            "Assets/Scripts/Input/",
            "Assets/Scripts/Interaction/",
            "Assets/Scripts/UI/PauseManager.cs",
            "Assets/Scripts/UI/MainMenuController.cs",
            "Assets/Scripts/UI/TutorialManager.cs",
            "Assets/Scripts/Spells/SpellManager.cs",
            "Assets/Scripts/Spells/AttackSpell.cs",
        };

        var forbidden = new (string label, string needle, string why)[]
        {
            ("legacy Input API", "Input.Get", "project is New Input System only"),
            ("legacy Input API", "Input.mousePosition", "project is New Input System only"),
            ("legacy Input API", "Input.mouseScrollDelta", "project is New Input System only"),
            ("direct device polling", "Keyboard.current", "must read the router, not devices"),
            ("direct device polling", "Mouse.current", "must read the router, not devices"),
            ("direct device polling", "Gamepad.current", "must read the router, not devices"),
            ("scene-wide name search", "GameObject.Find", "requires explicit references"),
            ("scene-wide type search", "FindFirstObjectByType", "requires explicit references"),
            ("scene-wide type search", "FindObjectOfType", "requires explicit references"),
            ("obsolete velocity property", ".velocity", "Unity 6 uses linearVelocity"),
        };

        int scanned = 0;
        foreach (string file in RuntimeSourceFiles())
        {
            if (!IsOwned(owned, file)) continue;

            string rel = file.Replace('\\', '/');
            string text = SafeRead(file);
            if (text == null) continue;

            scanned++;
            string[] lines = text.Split('\n');

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.StartsWith("//")) continue;

                // The Input/ layer is the single sanctioned owner of the Input System,
                // so it is the one place allowed to name a device.
                bool deviceRule = line.Contains("Keyboard.current") || line.Contains("Mouse.current") ||
                                  line.Contains("Gamepad.current");
                if (deviceRule && rel.Contains("/Input/")) continue;

                foreach (var rule in forbidden)
                {
                    if (!line.Contains(rule.needle)) continue;
                    Check($"{Path.GetFileName(rel)}:{i + 1} no {rule.label} ({rule.why})", false, line);
                }
            }
        }

        Check("owned runtime source was scanned", scanned >= 8, $"{scanned} file(s) scanned");

        // ---- project-wide: legacy Input API ----
        int legacyHits = 0;
        foreach (string file in RuntimeSourceFiles())
        {
            string text = SafeRead(file);
            if (text == null) continue;

            foreach (string line in text.Split('\n'))
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("//")) continue;
                if (!trimmed.Contains("Input.Get") &&
                    !trimmed.Contains("Input.mousePosition") &&
                    !trimmed.Contains("Input.mouseScrollDelta")) continue;

                legacyHits++;
                Check($"{Path.GetFileName(file)}: no legacy Input API", false, trimmed);
            }
        }
        Check("no legacy Input API anywhere in runtime source", legacyHits == 0, $"{legacyHits} hit(s)");

        // ---- project-wide: only CursorController touches the cursor ----
        var cursorOffenders = new List<string>();
        foreach (string file in RuntimeSourceFiles())
        {
            string rel = file.Replace('\\', '/');
            if (rel.Contains("/Input/")) continue;

            string text = SafeRead(file);
            if (text == null) continue;

            if (text.Contains("Cursor.lockState") || text.Contains("Cursor.visible"))
                cursorOffenders.Add(Path.GetFileName(rel));
        }

        Check("only CursorController touches Cursor.lockState/visible",
            cursorOffenders.Count == 0,
            cursorOffenders.Count == 0 ? "clean" : string.Join(", ", cursorOffenders));

        // ---- the retired bridge must stay deleted ----
        Check("PlayerInputHandler.cs is deleted",
            !File.Exists("Assets/Scripts/Player/PlayerInputHandler.cs"), "still present");
        Check("PlayerInputRouter.cs exists",
            File.Exists("Assets/Scripts/Input/PlayerInputRouter.cs"), "missing");
        Check("CursorController.cs exists",
            File.Exists("Assets/Scripts/Input/CursorController.cs"), "missing");
    }

    /// <summary>
    /// Every runtime .cs file, excluding editor tooling. Editor scripts legitimately
    /// search the scene - that is how the builder wires things - and the verification
    /// harness is test infrastructure, not gameplay.
    /// </summary>
    private static IEnumerable<string> RuntimeSourceFiles()
    {
        const string root = "Assets/Scripts";
        if (!Directory.Exists(root)) yield break;

        foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            string rel = file.Replace('\\', '/');
            if (rel.Contains("/Editor/") || rel.Contains("/Verification/")) continue;
            yield return file;
        }
    }

    private static bool IsOwned(List<string> owned, string file)
    {
        string rel = file.Replace('\\', '/');
        foreach (string prefix in owned)
        {
            if (rel.StartsWith(prefix)) return true;
        }
        return false;
    }

    private static string SafeRead(string file)
    {
        try
        {
            return File.ReadAllText(file);
        }
        catch (IOException)
        {
            return null;
        }
    }



    private static void CheckEventSystem(string defaultActionsPath)
    {
        EventSystem eventSystem = Object.FindFirstObjectByType<EventSystem>();
        CheckRef("EventSystem present", eventSystem);
        if (eventSystem == null) return;

        Check("EventSystem is active", eventSystem.isActiveAndEnabled, eventSystem.isActiveAndEnabled.ToString());

        InputSystemUIInputModule module = eventSystem.GetComponent<InputSystemUIInputModule>();
        CheckRef("InputSystemUIInputModule present", module);

        // activeInputHandler = 1 means the legacy module can never receive input.
        if (eventSystem.GetComponent<StandaloneInputModule>() != null)
            Check("no legacy StandaloneInputModule", false, "present");

        if (module == null) return;

        CheckRef("UI module has an actions asset", module.actionsAsset);
        if (module.actionsAsset != null)
        {
            Check("UI module uses the project default actions",
                module.actionsAsset.name == "InputSystem_Actions",
                module.actionsAsset.name);

            string expectedPath = AssetDatabase.GetAssetPath(module.actionsAsset);
            Check("UI actions asset path", expectedPath == defaultActionsPath, expectedPath);

            InputActionMap ui = module.actionsAsset.FindActionMap("UI", throwIfNotFound: false);
            Check("UI action map exists", ui != null, "missing");
            if (ui != null)
            {
                foreach (string action in new[] { "Point", "Click", "Navigate", "Submit", "Cancel", "ScrollWheel" })
                {
                    InputAction found = ui.FindAction(action, throwIfNotFound: false);
                    Check($"UI action '{action}' exists", found != null, "missing");
                }
            }
        }
    }

    // -----------------------------------------------------------------
    // BUILD SETTINGS
    // -----------------------------------------------------------------

    private static void CheckBuildSettings()
    {
        Section("BUILD SETTINGS");
        var scenes = EditorBuildSettings.scenes;
        Check("3 scenes in build", scenes.Length == 3, $"got {scenes.Length}");
        if (scenes.Length >= 3)
        {
            Check("index 0 is MainMenu", scenes[0].path == MenuScene, scenes[0].path);
            Check("index 1 is Level1", scenes[1].path == Level1Builder.ScenePath, scenes[1].path);
            Check("index 2 is TinyWizard", scenes[2].path == GameplayScene, scenes[2].path);
            Check("all scenes enabled", scenes[0].enabled && scenes[1].enabled && scenes[2].enabled, "one disabled");
        }
    }

    // -----------------------------------------------------------------
    // REPORTING
    // -----------------------------------------------------------------

    private static void Section(string title)
    {
        Report.AppendLine();
        Report.AppendLine($"--- {title} ---");
    }

    private static void Check(string label, bool ok, string detail)
    {
        if (ok)
        {
            _pass++;
            Report.AppendLine($"  PASS  {label}");
        }
        else
        {
            _fail++;
            Report.AppendLine($"  FAIL  {label}  [{detail}]");
        }
    }

    /// <summary>
    /// Checks a serialized field by name. A renamed or removed field is reported as
    /// a failure instead of throwing, so the report always completes.
    /// </summary>
    private static void CheckProp(string label, SerializedObject so, string path,
        System.Func<SerializedProperty, bool> predicate, System.Func<SerializedProperty, object> describe)
    {
        SerializedProperty p = so.FindProperty(path);
        if (p == null)
        {
            Check(label, false, $"serialized field '{path}' not found");
            return;
        }
        Check(label, predicate(p), $"got {describe(p)}");
    }

    private static void CheckRef(string label, Object value, bool expectNull = false)
    {
        if (expectNull)
            Check(label, value == null, value != null ? value.name : "null");
        else
            Check(label, value != null, "null");
    }
}
