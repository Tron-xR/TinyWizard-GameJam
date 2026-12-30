using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

public class AnimatorSetupHelper
{
    private const string FBX_PATH = "Assets/Animations/PlayerAnimation.fbx";
    private const string MODEL_FBX_PATH = "Assets/Animations/animated_wizard_final.fbx";
    private const string CONTROLLER_PATH = "Assets/Animations/PlayerController.controller";
    private const string CLIP_FOLDER = "Assets/Animations/Generated";

    [MenuItem("Tiny Wizard/Setup Player Animations")]
    public static void SetupPlayerAnimations()
    {
        ResetModelFBXClips();
        ConfigureFBXClips();
        CreateAnimatorController();
        AssignClipsToController();
        AssignControllerToPlayer();
        EditorUtility.DisplayDialog("Done", "Player animations set up!\nClips: idle, walk, run, jump\nController assigned to Player Animator.", "OK");
    }

    private static void ConfigureFBXClips()
    {
        ConfigureSingleFBX(FBX_PATH);
    }

    private static void ResetModelFBXClips()
    {
        ModelImporter importer = AssetImporter.GetAtPath(MODEL_FBX_PATH) as ModelImporter;
        if (importer == null) return;
        if (importer.clipAnimations == null || importer.clipAnimations.Length == 0) return;
        importer.clipAnimations = new ModelImporterClipAnimation[0];
        importer.SaveAndReimport();
        Debug.Log("Reset clips on " + MODEL_FBX_PATH);
    }

    private static void ConfigureSingleFBX(string path)
    {
        ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null)
        {
            Debug.LogWarning("FBX not found at: " + path);
            return;
        }

        int[] firstFrames = { 0, 56, 130, 190 };
        int[] lastFrames = { 56, 130, 190, 247 };
        string[] names = { "idle", "walk", "run", "jump" };
        bool[] loops = { true, true, true, false };

        ModelImporterClipAnimation[] clips = new ModelImporterClipAnimation[4];
        for (int i = 0; i < 4; i++)
        {
            clips[i] = new ModelImporterClipAnimation
            {
                name = names[i],
                firstFrame = firstFrames[i],
                lastFrame = lastFrames[i],
                loop = loops[i],
                loopTime = loops[i]
            };
        }

        importer.clipAnimations = clips;
        importer.SaveAndReimport();

        Debug.Log("Clips configured for " + path + ": idle(0-56), walk(56-130), run(130-190), jump(190-247)");
    }

    public static void CreateAnimatorController()
    {
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(CONTROLLER_PATH) != null)
            AssetDatabase.DeleteAsset(CONTROLLER_PATH);

        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(CONTROLLER_PATH);

        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
        controller.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
        controller.AddParameter("JumpTrigger", AnimatorControllerParameterType.Trigger);

        // Both are set by SpellManager.TriggerCastAnimation.
        controller.AddParameter("SpellType", AnimatorControllerParameterType.Int);
        controller.AddParameter("CastTrigger", AnimatorControllerParameterType.Trigger);

        AnimatorControllerLayer baseLayer = controller.layers[0];
        baseLayer.name = "Base Layer";

        AnimatorState idleState = baseLayer.stateMachine.AddState("Idle", new Vector3(250, 0, 0));
        AnimatorState walkState = baseLayer.stateMachine.AddState("Walk", new Vector3(250, 100, 0));
        AnimatorState runState = baseLayer.stateMachine.AddState("Run", new Vector3(250, 200, 0));
        AnimatorState jumpState = baseLayer.stateMachine.AddState("Jump", new Vector3(250, 300, 0));
        AnimatorState fallState = baseLayer.stateMachine.AddState("Fall", new Vector3(250, 400, 0));

        AnimatorState castState = baseLayer.stateMachine.AddState("Cast", new Vector3(500, 0, 0));

        baseLayer.stateMachine.defaultState = idleState;

        AnimatorStateTransition anyToCast = baseLayer.stateMachine.AddAnyStateTransition(castState);
        anyToCast.hasExitTime = false;
        anyToCast.duration = 0.05f;
        anyToCast.AddCondition(AnimatorConditionMode.If, 0, "CastTrigger");

        AnimatorStateTransition castToIdle = castState.AddTransition(idleState);
        castToIdle.hasExitTime = true;
        castToIdle.exitTime = 1f;
        castToIdle.duration = 0.1f;

        // Speed is metres per second: the player walks at 5 and sprints at 8.
        AnimatorStateTransition idleToWalk = idleState.AddTransition(walkState);
        idleToWalk.hasExitTime = false;
        idleToWalk.exitTime = 0.8f;
        idleToWalk.duration = 0.1f;
        idleToWalk.AddCondition(AnimatorConditionMode.Greater, 0.5f, "Speed");

        AnimatorStateTransition walkToIdle = walkState.AddTransition(idleState);
        walkToIdle.hasExitTime = false;
        walkToIdle.exitTime = 0.9f;
        walkToIdle.duration = 0.2f;
        walkToIdle.AddCondition(AnimatorConditionMode.Less, 0.3f, "Speed");

        AnimatorStateTransition walkToRun = walkState.AddTransition(runState);
        walkToRun.hasExitTime = false;
        walkToRun.exitTime = 0.8f;
        walkToRun.duration = 0.15f;
        walkToRun.AddCondition(AnimatorConditionMode.Greater, 6.5f, "Speed");

        AnimatorStateTransition runToWalk = runState.AddTransition(walkState);
        runToWalk.hasExitTime = false;
        runToWalk.exitTime = 0.8f;
        runToWalk.duration = 0.15f;
        runToWalk.AddCondition(AnimatorConditionMode.Less, 6f, "Speed");

        AnimatorStateTransition runToIdle = runState.AddTransition(idleState);
        runToIdle.hasExitTime = false;
        runToIdle.exitTime = 0.9f;
        runToIdle.duration = 0.2f;
        runToIdle.AddCondition(AnimatorConditionMode.Less, 0.05f, "Speed");

        AnimatorStateTransition anyToJump = baseLayer.stateMachine.AddAnyStateTransition(jumpState);
        anyToJump.hasExitTime = false;
        anyToJump.exitTime = 0.7f;
        anyToJump.duration = 0.1f;
        anyToJump.AddCondition(AnimatorConditionMode.If, 0, "JumpTrigger");

        AnimatorStateTransition jumpToFall = jumpState.AddTransition(fallState);
        jumpToFall.hasExitTime = false;
        jumpToFall.exitTime = 0.7f;
        jumpToFall.duration = 0.05f;
        jumpToFall.AddCondition(AnimatorConditionMode.IfNot, 0, "IsGrounded");

        // A hop that lands before Jump sees IsGrounded go false would otherwise stay in Jump.
        AnimatorStateTransition jumpToIdle = jumpState.AddTransition(idleState);
        jumpToIdle.hasExitTime = true;
        jumpToIdle.exitTime = 1f;
        jumpToIdle.duration = 0.1f;
        jumpToIdle.AddCondition(AnimatorConditionMode.If, 0, "IsGrounded");

        AnimatorStateTransition fallToIdle = fallState.AddTransition(idleState);
        fallToIdle.hasExitTime = false;
        fallToIdle.exitTime = 0.9f;
        fallToIdle.duration = 0.1f;
        fallToIdle.AddCondition(AnimatorConditionMode.If, 0, "IsGrounded");

        AnimatorStateTransition fallToWalk = fallState.AddTransition(walkState);
        fallToWalk.hasExitTime = false;
        fallToWalk.exitTime = 0.9f;
        fallToWalk.duration = 0.1f;
        fallToWalk.AddCondition(AnimatorConditionMode.If, 0, "IsGrounded");
        fallToWalk.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();

        Debug.Log("Animator Controller created at: " + CONTROLLER_PATH);
    }

    private static void AssignClipsToController()
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(CONTROLLER_PATH);
        if (controller == null)
        {
            Debug.LogWarning("Controller not found. Create it first.");
            return;
        }

        Object[] fbxClips = AssetDatabase.LoadAllAssetRepresentationsAtPath(FBX_PATH);

        AssignClipToState(controller, "Idle", fbxClips, "idle");
        AssignClipToState(controller, "Walk", fbxClips, "walk");
        AssignClipToState(controller, "Run", fbxClips, "run");
        AssignClipToState(controller, "Jump", fbxClips, "jump");
        AssignClipToState(controller, "Fall", fbxClips, "fall");
        AssignClipToState(controller, "Cast", fbxClips, "cast");

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();

        Debug.Log("Animation clips assigned to controller states.");
    }

    private static void AssignClipToState(AnimatorController controller, string stateName, Object[] clips, string clipName)
    {
        AnimationClip clip = null;
        foreach (Object obj in clips)
        {
            if (obj is AnimationClip candidate && candidate.name == clipName) clip = candidate;
        }

        if (clip == null) clip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{CLIP_FOLDER}/{clipName}.anim");
        if (clip == null)
        {
            Debug.LogWarning($"No clip '{clipName}' for state '{stateName}'. Run 'Tiny Wizard/Build Player Visual'.");
            return;
        }

        foreach (ChildAnimatorState state in controller.layers[0].stateMachine.states)
        {
            if (state.state.name == stateName) state.state.motion = clip;
        }
    }

    private static void AssignControllerToPlayer()
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(CONTROLLER_PATH);
        if (controller == null) return;

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null) player = GameObject.Find("Player");
        if (player == null)
        {
            Debug.LogWarning("No Player found to assign animator controller.");
            return;
        }

        Animator animator = player.GetComponentInChildren<Animator>();
        if (animator == null)
        {
            Debug.LogWarning("No Animator found on Player or its children.");
            return;
        }

        animator.runtimeAnimatorController = controller;
        animator.avatar = null;
        EditorUtility.SetDirty(animator);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"Animator Controller assigned to {animator.gameObject.name}.");
    }

    /// <summary>
    /// Shows the wizard model in place of the placeholder cube and animates it. The
    /// Animator stays on the Player root, so FootstepAudio receives the clip events.
    /// </summary>
    [MenuItem("Tiny Wizard/Build Player Visual")]
    public static void BuildPlayerVisual()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null)
        {
            Debug.LogError("Player visual not built: needs an object tagged 'Player'.");
            return;
        }

        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(WizardModelBuilder.PrefabPath);
        if (modelAsset == null) modelAsset = WizardModelBuilder.Build();

        Transform old = player.transform.Find("Model");
        if (old != null) Object.DestroyImmediate(old.gameObject);

        // Model carries the fit to the capsule; Rig is left at identity for the clips.
        Transform model = new GameObject("Model").transform;
        model.SetParent(player.transform, false);
        model.localPosition = new Vector3(0f, -0.5f, 0f);
        model.localScale = Vector3.one * 0.44f;

        Transform rig = new GameObject("Rig").transform;
        rig.SetParent(model, false);

        GameObject wizard = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, rig);
        wizard.name = "Wizard";

        Transform cube = player.transform.Find("Model Cube");
        if (cube != null) cube.gameObject.SetActive(false);

        PlayerHealth health = player.GetComponent<PlayerHealth>();
        if (health != null)
        {
            SerializedObject so = new SerializedObject(health);
            so.FindProperty("playerRenderer").objectReferenceValue = wizard.transform.Find("body").GetComponent<Renderer>();
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        CreateProceduralClips(wizard.transform.Find("hat").localPosition.y);
        // Every level uses this controller. Recreating it would break the link in the other scenes.
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(CONTROLLER_PATH) == null) CreateAnimatorController();
        AssignClipsToController();
        AssignControllerToPlayer();
    }

    private const string RigPath = "Model/Rig";
    private const string HatPath = "Model/Rig/Wizard/hat";
    private const string ArmLPath = "Model/Rig/Wizard/armL";
    private const string ArmRPath = "Model/Rig/Wizard/armR";
    private const string FootLPath = "Model/Rig/Wizard/footL";
    private const string FootRPath = "Model/Rig/Wizard/footR";
    private const string TurnX = "localEulerAnglesRaw.x";
    private const string TurnZ = "localEulerAnglesRaw.z";

    /// <summary>
    /// The mesh has no skeleton and PlayerAnimation.fbx has no takes, so the clips move
    /// the whole rig, swing the arms and feet, and let the hat lag behind. A clip of the same name in the FBX wins.
    /// </summary>
    private static void CreateProceduralClips(float hatY)
    {
        if (!AssetDatabase.IsValidFolder(CLIP_FOLDER))
            AssetDatabase.CreateFolder("Assets/Animations", "Generated");

        AnimationClip idle = new AnimationClip();
        Curve(idle, RigPath, "m_LocalPosition.y", 0f, 0f, 1f, 0.08f, 2f, 0f);
        Curve(idle, HatPath, "m_LocalPosition.y", 0f, hatY, 1.15f, hatY + 0.05f, 2f, hatY);
        Curve(idle, ArmLPath, TurnZ, 0f, 0f, 1.1f, -7f, 2f, 0f);
        SaveClip(idle, "idle", true);

        // Two steps per loop: a waddle from foot to foot.
        SaveClip(Stride(0.6f, 0.14f, 6f, 4f, 32f, hatY), "walk", true);
        SaveClip(Stride(0.4f, 0.24f, 8f, 13f, 50f, hatY), "run", true);

        AnimationClip jump = new AnimationClip();
        Curve(jump, RigPath, "m_LocalScale.y", 0f, 0.8f, 0.1f, 1.15f, 0.35f, 1f);
        Curve(jump, RigPath, "localEulerAnglesRaw.x", 0f, 0f, 0.15f, -10f, 0.35f, -6f);
        Curve(jump, ArmLPath, TurnZ, 0f, 0f, 0.15f, -55f, 0.35f, -40f);
        Curve(jump, FootLPath, TurnX, 0f, 0f, 0.15f, 35f, 0.35f, 25f);
        Curve(jump, FootRPath, TurnX, 0f, 0f, 0.15f, -25f, 0.35f, -15f);
        SaveClip(jump, "jump", false);

        AnimationClip fall = new AnimationClip();
        Curve(fall, RigPath, "localEulerAnglesRaw.z", 0f, -4f, 0.25f, 4f, 0.5f, -4f);
        Curve(fall, HatPath, "m_LocalPosition.y", 0f, hatY + 0.2f, 0.25f, hatY + 0.28f, 0.5f, hatY + 0.2f);
        Curve(fall, ArmLPath, TurnZ, 0f, -40f, 0.25f, -65f, 0.5f, -40f);
        Curve(fall, FootLPath, TurnX, 0f, 25f, 0.25f, -10f, 0.5f, 25f);
        Curve(fall, FootRPath, TurnX, 0f, -15f, 0.25f, 20f, 0.5f, -15f);
        SaveClip(fall, "fall", true);

        AnimationClip cast = new AnimationClip();
        Curve(cast, RigPath, "localEulerAnglesRaw.x", 0f, 0f, 0.1f, -14f, 0.2f, 22f, 0.35f, 0f);
        Curve(cast, ArmRPath, TurnX, 0f, 0f, 0.1f, -30f, 0.2f, 40f, 0.35f, 0f);
        Curve(cast, ArmLPath, TurnZ, 0f, 0f, 0.2f, -35f, 0.35f, 0f);
        SaveClip(cast, "cast", false);
    }

    private static AnimationClip Stride(float length, float hop, float sway, float lean, float swing, float hatY)
    {
        float q = length * 0.25f;
        AnimationClip clip = new AnimationClip();
        Curve(clip, RigPath, "m_LocalPosition.y", 0f, 0f, q, hop, q * 2f, 0f, q * 3f, hop, length, 0f);
        Curve(clip, RigPath, "localEulerAnglesRaw.z", 0f, 0f, q, sway, q * 2f, 0f, q * 3f, -sway, length, 0f);
        Curve(clip, RigPath, "localEulerAnglesRaw.x", 0f, lean, length, lean);
        Curve(clip, HatPath, "m_LocalPosition.y", 0f, hatY + hop * 0.3f, q, hatY, q * 2f, hatY + hop * 0.3f,
            q * 3f, hatY, length, hatY + hop * 0.3f);
        // Legs are widest when a foot lands. The staff arm swings less, to keep the staff upright.
        Curve(clip, FootLPath, TurnX, 0f, -swing, q * 2f, swing, length, -swing);
        Curve(clip, FootRPath, TurnX, 0f, swing, q * 2f, -swing, length, swing);
        Curve(clip, ArmLPath, TurnX, 0f, swing, q * 2f, -swing, length, swing);
        Curve(clip, ArmRPath, TurnX, 0f, -swing * 0.25f, q * 2f, swing * 0.25f, length, -swing * 0.25f);
        AnimationUtility.SetAnimationEvents(clip, new[]
        {
            new AnimationEvent { functionName = "OnFootstep", time = 0f },
            new AnimationEvent { functionName = "OnFootstep", time = q * 2f },
        });
        return clip;
    }

    /// <summary>Keys are time, value pairs.</summary>
    private static void Curve(AnimationClip clip, string path, string property, params float[] keys)
    {
        AnimationCurve curve = new AnimationCurve();
        for (int i = 0; i < keys.Length; i += 2) curve.AddKey(keys[i], keys[i + 1]);
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), property), curve);
    }

    private static void SaveClip(AnimationClip clip, string name, bool loop)
    {
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        AssetDatabase.CreateAsset(clip, $"{CLIP_FOLDER}/{name}.anim");
    }
}
