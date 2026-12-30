using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Builds Level1.unity, the first puzzle level: a kitchen counter that runs along +Z, solved
/// with the attack spell alone by a half-size wizard.
///
/// The player, camera, HUD and pause menu are taken from TinyWizard.unity, so they stay wired
/// by the existing builder. Everything else is placed here from the KayKit Restaurant Bits
/// models. One model unit is 8 metres for furniture; the counter top is y = 0.
/// </summary>
public static class Level1Builder
{
    public const string SceneName = "Level1";
    public const string ScenePath = "Assets/Scenes/Level1.unity";

    private const string SourceScenePath = "Assets/Scenes/TinyWizard.unity";
    private const string ModelFolder = "Assets/ThirdParty/KayKit_RestaurantBits";
    private const string MaterialFolder = "Assets/Materials/Generated";
    private const float Giant = 8f;
    private const float FloorY = -8f;
    private const float WizardSize = 0.5f;

    private static readonly HashSet<string> KeptRoots = new HashSet<string>
    {
        "Player", "Main Camera Rig", "EventSystem", "Global Volume", "WinCanvas", "Canvas", "GameManager", "PauseCanvas",
    };

    private static Transform root;
    private static Material food;
    private static Material crystalOff;
    private static Material crystalOn;

    [MenuItem("Tiny Wizard/Build Level 1 (Countertop)", priority = 19)]
    public static void Build()
    {
        if (!Application.isBatchMode)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (System.IO.File.Exists(ScenePath) && !EditorUtility.DisplayDialog("Rebuild Level 1",
                    "This replaces Level1.unity, including changes made to it by hand.", "Rebuild", "Cancel")) return;
        }

        // Saving under the new path makes Level1 the open scene and leaves the source untouched.
        Scene scene = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single);
        EditorSceneManager.SaveScene(scene, ScenePath);
        foreach (GameObject go in scene.GetRootGameObjects())
        {
            if (!KeptRoots.Contains(go.name)) Object.DestroyImmediate(go);
        }

        food = Asset("KayKit_Restaurant", Color.white, 0f,
            AssetDatabase.LoadAssetAtPath<Texture2D>(ModelFolder + "/restaurantbits_texture.png"));
        crystalOff = Asset("Crystal_Off", new Color(0.55f, 0.5f, 0.75f), 0f);
        crystalOn = Asset("Crystal_On", new Color(1f, 0.85f, 0.3f), 1.5f);

        root = new GameObject("Level").transform;
        BuildRoom();
        BuildLight();

        PlayerController player = PreparePlayer();

        Group("Puzzle 1 - Light the crystal");
        PuzzleSwitch bridgeCrystal = Crystal(new Vector3(0f, 0f, 27f), "jar_B_large", 2.5f, 0f);
        Mover("Bridge", "cuttingboard", new Vector3(0f, -7.8f, 20f), Quaternion.Euler(0f, 90f, 0f),
            new Vector3(5.33f, 2f, 5.33f), new Vector3(0f, 7.5f, 0f), 6f, bridgeCrystal);

        Group("Puzzle 2 - Weigh down the plate");
        PickupObject cheese = BuildPlatePuzzle();

        Group("Puzzle 3 - Build the burger");
        BuildBurgerPuzzle();

        Group("Puzzle 4 - Cross in time");
        PuzzleSwitch timedCrystal = Crystal(new Vector3(-4.5f, 0f, 74f), "jar_A_large", 4f, 10f);
        float[] x = { 1f, -1f, 1f };
        for (int i = 0; i < x.Length; i++)
        {
            Mover("Rising Plate " + (i + 1), "plate", new Vector3(x[i], -7.9f, 59f + 5f * i), Quaternion.identity,
                Vector3.one * 3.4f, new Vector3(0f, 7.6f, 0f), 12f, timedCrystal);
        }

        Group("Goal");
        BuildGoal();

        Group("Guide");
        BuildGuide(player, cheese);

        EditorSceneManager.SaveScene(scene);
        VerticalSliceBuilder.AddScenesToBuildSettings();
        Debug.Log("[Level1Builder] Built " + ScenePath);
    }

    // ==================================================================
    // ROOM
    // ==================================================================

    private static void BuildRoom()
    {
        Group("Room");
        Quaternion faceRight = Quaternion.Euler(0f, 90f, 0f);
        Quaternion faceLeft = Quaternion.Euler(0f, -90f, 0f);

        string[] counters = { "A", "B", "A", "B" };
        float[] counterZ = { 8f, 32f, 48f, 80f };
        for (int i = 0; i < counterZ.Length; i++)
        {
            Prop($"kitchencounter_straight_{counters[i]}_backsplash", new Vector3(0f, FloorY, counterZ[i]), faceRight, Giant);
        }

        for (int i = 0; i < 4; i++)
        {
            float z = 32f * i;
            string wall = i == 1 || i == 2 ? "wall_window_closed" : "wall";
            Prop(wall, new Vector3(-10f, FloorY, z), faceRight, Giant);
            Prop("wall", new Vector3(58f, FloorY, z), faceLeft, Giant);
            Prop("floor_kitchen", new Vector3(8f, FloorY - 4f, z), Quaternion.identity, Giant);
            Prop("floor_kitchen", new Vector3(40f, FloorY - 4f, z), Quaternion.identity, Giant);
        }
        foreach (float x in new[] { 8f, 40f })
        {
            Prop("wall", new Vector3(x, FloorY, -18f), Quaternion.identity, Giant);
            Prop("wall", new Vector3(x, FloorY, 114f), Quaternion.identity, Giant);
        }

        Prop("kitchencabinet", new Vector3(-8f, FloorY, 8f), faceRight, Giant);
        Prop("shelf_papertowel_decorated", new Vector3(-8f, 11f, 48f), faceRight, Giant);
        Prop("kitchencabinet_half", new Vector3(-8f, FloorY, 80f), faceRight, Giant);
        Prop("oven", new Vector3(0f, FloorY, -11f), Quaternion.identity, Giant);
        Prop("fridge_A", new Vector3(0f, FloorY, 98f), Quaternion.Euler(0f, 180f, 0f), Giant);

        // The far side of the room, for scale.
        Prop("table_round_A_decorated", new Vector3(34f, FloorY, 30f), Quaternion.identity, Giant);
        Prop("chair_A", new Vector3(34f, FloorY, 12f), Quaternion.identity, Giant);
        Prop("chair_A", new Vector3(34f, FloorY, 48f), Quaternion.Euler(0f, 180f, 0f), Giant);
        Prop("stove_multi_decorated", new Vector3(48f, FloorY, 72f), faceLeft, Giant);
        Prop("extractorhood", new Vector3(56f, FloorY, 72f), faceLeft, Giant);
        Prop("kitchencounter_straight_A_backsplash", new Vector3(48f, FloorY, 88f), faceLeft, Giant);
        Prop("kitchencounter_straight_B_backsplash", new Vector3(48f, FloorY, 56f), faceLeft, Giant);
        Prop("crate_tomatoes", new Vector3(26f, FloorY, 74f), Quaternion.Euler(0f, 20f, 0f), 6f);
        Prop("crate_lettuce", new Vector3(24f, FloorY, 92f), Quaternion.Euler(0f, -15f, 0f), 6f);
        Prop("crate_carrots", new Vector3(20f, FloorY, 8f), Quaternion.Euler(0f, 10f, 0f), 6f);

        // Things left on the counter.
        Prop("ketchup", new Vector3(-5f, 0f, 5f), Quaternion.identity, 4.5f);
        Prop("mustard", new Vector3(-5.6f, 0f, 7.5f), Quaternion.Euler(0f, 40f, 0f), 4.5f);
        Prop("food_ingredient_carrot_chopped", new Vector3(5f, 0f, 6f), Quaternion.Euler(0f, 60f, 0f), 3f);
        Prop("papertowel", new Vector3(-5f, 0f, 12.5f), Quaternion.identity, 5f);
        Prop("food_ingredient_onion", new Vector3(5.5f, 0f, 12.5f), Quaternion.identity, 2.5f);
        Prop("jar_C_large", new Vector3(-5.5f, 0f, 27f), Quaternion.identity, 4f);
        Prop("pot_A", new Vector3(-5f, 0f, 53.5f), Quaternion.Euler(0f, 90f, 0f), 3f);
        Prop("dishrack_plates", new Vector3(-4f, 0f, 84f), Quaternion.Euler(0f, 90f, 0f), 4.5f);
        Prop("food_ingredient_tomato", new Vector3(5.5f, 0f, 77f), Quaternion.identity, 3f);
        Prop("food_ingredient_onion", new Vector3(5.5f, 0f, 84.5f), Quaternion.identity, 3f);
    }

    private static void BuildLight()
    {
        Light sun = new GameObject("Sun").AddComponent<Light>();
        sun.transform.SetParent(root, false);
        sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.95f, 0.85f);
        sun.intensity = 1.3f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.6f;

        RenderSettings.sun = sun;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.75f, 0.82f, 0.95f);
        RenderSettings.ambientEquatorColor = new Color(0.75f, 0.68f, 0.65f);
        RenderSettings.ambientGroundColor = new Color(0.5f, 0.42f, 0.42f);
        RenderSettings.fog = false;
    }

    // ==================================================================
    // PLAYER + UI
    // ==================================================================

    private static PlayerController PreparePlayer()
    {
        PlayerController player = Object.FindFirstObjectByType<PlayerController>();
        player.transform.SetPositionAndRotation(new Vector3(0f, 0.3f, 3f), Quaternion.identity);
        player.transform.localScale = Vector3.one * WizardSize;

        Set(player.GetComponent<SpellManager>(), "unlockedSpells", 1);

        // Carried things ride above the hands, clear of the small body.
        player.transform.Find("HoldPoint").localPosition = new Vector3(0f, 1f, 1.7f);

        Camera camera = Object.FindFirstObjectByType<ThirdPersonCamera>().GetComponent<Camera>();
        camera.nearClipPlane = 0.05f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.98f, 0.9f, 0.78f);
        return player;
    }

    private static void BuildGuide(PlayerController player, PickupObject cheese)
    {
        Transform canvas = Object.FindFirstObjectByType<ManaUI>().transform.parent;
        GameObject label = new GameObject("HintText", typeof(RectTransform), typeof(Text), typeof(Outline));
        label.transform.SetParent(canvas, false);
        RectTransform rect = (RectTransform)label.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -150f);
        rect.sizeDelta = new Vector2(1300f, 90f);
        Text text = label.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 28;
        text.alignment = TextAnchor.UpperCenter;
        text.raycastTarget = false;
        label.GetComponent<Outline>().effectColor = new Color(0.2f, 0.1f, 0.25f, 0.9f);
        label.GetComponent<Outline>().effectDistance = new Vector2(2f, 2f);

        (float x, float z, string hint)[] sections =
        {
            (0f, 3f, "You are very, very small. Cross the counter and find something magic to eat."),
            (0f, 9f, "Too far to jump. Aim at the crystal on the jar and cast your spell."),
            (0f, 25.2f, "The gate opens only while something weighs down the red plate."),
            (0f, 41f, "Copy the burger. Hit the fillings in order, from the bottom to the top."),
            (0f, 52.5f, "This crystal fades. Light it, then cross before the plates drop."),
            (0f, 73.2f, "The magic burger! Take a bite."),
        };

        LevelGuide guide = new GameObject("LevelGuide").AddComponent<LevelGuide>();
        guide.transform.SetParent(root, false);
        SerializedObject so = new SerializedObject(guide);
        so.FindProperty("player").objectReferenceValue = player;
        so.FindProperty("hintText").objectReferenceValue = text;
        SerializedProperty list = so.FindProperty("sections");
        list.arraySize = sections.Length;
        for (int i = 0; i < sections.Length; i++)
        {
            Transform point = new GameObject("Checkpoint " + (i + 1)).transform;
            point.SetParent(guide.transform, false);
            point.position = new Vector3(sections[i].x, 0.3f, sections[i].z);
            list.GetArrayElementAtIndex(i).FindPropertyRelative("checkpoint").objectReferenceValue = point;
            list.GetArrayElementAtIndex(i).FindPropertyRelative("hint").stringValue = sections[i].hint;
        }
        SerializedProperty props = so.FindProperty("props");
        props.arraySize = 1;
        props.GetArrayElementAtIndex(0).objectReferenceValue = cheese;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ==================================================================
    // PUZZLES
    // ==================================================================

    private static PuzzleSwitch Crystal(Vector3 position, string jar, float jarScale, float duration)
    {
        GameObject stand = Prop(jar, position, Quaternion.identity, jarScale);
        GameObject target = new GameObject("Crystal", typeof(SphereCollider));
        target.transform.SetParent(root, false);
        target.transform.position = position + Vector3.up * (WorldBounds(stand).size.y + 0.9f);
        target.GetComponent<SphereCollider>().radius = 0.75f;

        Gem("Gem", target.transform, Vector3.zero, 0.85f, crystalOff);
        Transform lit = Gem("Lit", target.transform, Vector3.zero, 1.05f, crystalOn);
        return Target(target, lit, duration);
    }

    private static SpellTarget Target(GameObject go, Transform lit, float duration)
    {
        Light glow = lit.gameObject.AddComponent<Light>();
        glow.color = crystalOn.color;
        glow.range = 6f;
        glow.intensity = 6f;

        SpellTarget target = go.AddComponent<SpellTarget>();
        Set(target, "litVisual", lit);
        Set(target, "duration", duration);
        Sounds(target, "attack_impact", duration > 0f ? "fly_hit" : null);
        return target;
    }

    private static Transform Gem(string name, Transform parent, Vector3 position, float size, Material material)
    {
        GameObject gem = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(gem.GetComponent<Collider>());
        gem.name = name;
        gem.transform.SetParent(parent, false);
        gem.transform.localPosition = position;
        gem.transform.localRotation = Quaternion.Euler(45f, 0f, 35.3f);
        gem.transform.localScale = Vector3.one * size;
        gem.GetComponent<Renderer>().sharedMaterial = material;
        return gem.transform;
    }

    private static PickupObject BuildPlatePuzzle()
    {
        // A staircase of burger layers, each one jump higher than the last.
        string[] layers = { "food_ingredient_bun_bottom", "food_ingredient_burger_cooked", "food_ingredient_vegetableburger_cooked" };
        Vector3[] stacks = { new Vector3(5f, 0f, 28.5f), new Vector3(5.5f, 0f, 32.3f), new Vector3(2f, 0f, 34f) };
        float top = 0f;
        for (int i = 0; i < stacks.Length; i++)
        {
            top = 0f;
            for (int layer = 0; layer <= i; layer++)
            {
                GameObject step = Prop(layers[layer], stacks[i] + Vector3.up * top, Quaternion.identity, 5f, convex: true);
                top = WorldBounds(step).max.y;
            }
        }

        GameObject cheese = Prop("food_ingredient_cheese", stacks[2] + Vector3.up * (top + 0.1f), Quaternion.identity, 1.1f, solid: false);
        cheese.name = "Cheese";
        cheese.isStatic = false;
        FitBox(cheese);
        Rigidbody body = cheese.AddComponent<Rigidbody>();
        body.mass = 2f;
        body.angularDamping = 2f;
        PickupObject pickup = cheese.AddComponent<PickupObject>();
        Set(pickup, "promptText", "Pick up cheese");

        Material off = Asset("Plate_Off", new Color(0.95f, 0.3f, 0.3f), 0f);
        Material on = Asset("Plate_On", new Color(0.35f, 0.9f, 0.45f), 0.6f);
        GameObject dish = Prop("plate", new Vector3(-4f, 0f, 32f), Quaternion.identity, 3.2f, convex: true);
        // Flattened so its rim is low enough to walk over.
        dish.transform.localScale = new Vector3(3.2f, 0.9f, 3.2f);
        Renderer dishRenderer = dish.GetComponentInChildren<Renderer>();
        dishRenderer.sharedMaterial = off;

        PressurePlate plate = new GameObject("PressurePlate").AddComponent<PressurePlate>();
        plate.transform.SetParent(root, false);
        plate.transform.position = new Vector3(-4f, 0.6f, 32f);
        Set(plate, "senseSize", new Vector3(2.4f, 1f, 2.4f));
        Set(plate, "plateRenderer", dishRenderer);
        Set(plate, "offMaterial", off);
        Set(plate, "onMaterial", on);
        Sounds(plate, "pickup", "fly_hit");

        Gate(38.5f, plate);
        return pickup;
    }

    private static void BuildBurgerPuzzle()
    {
        string[] burger =
        {
            "food_ingredient_bun_bottom", "food_ingredient_lettuce_slice", "food_ingredient_burger_cooked",
            "food_ingredient_cheese_slice", "food_ingredient_tomato_slice", "food_ingredient_bun_top",
        };
        for (int i = 0; i < burger.Length; i++)
        {
            Prop(burger[i], new Vector3(-5.2f, 0.1f + i * 0.95f, 45.5f), Quaternion.Euler(-12f, 25f * i, 0f), 3.4f, solid: false);
        }

        // Left to right on the counter. The numbers are places in the burger.
        int[] places = { 3, 1, 4, 2 };
        SpellTarget[] order = new SpellTarget[places.Length];
        for (int i = 0; i < places.Length; i++)
        {
            Vector3 position = new Vector3(-2f + 3f * i, 0f, 46f);
            GameObject stand = Prop("jar_B_small", position, Quaternion.identity, 2.2f);
            GameObject target = new GameObject("Filling " + burger[places[i]], typeof(SphereCollider));
            target.transform.SetParent(root, false);
            target.transform.position = position + Vector3.up * (WorldBounds(stand).size.y + 1f);
            target.GetComponent<SphereCollider>().radius = 0.8f;

            GameObject filling = Prop(burger[places[i]], target.transform.position, Quaternion.Euler(-65f, 0f, 0f), 2.3f, solid: false);
            filling.transform.SetParent(target.transform, true);
            filling.isStatic = false;

            Transform lit = Gem("Lit", target.transform, new Vector3(0f, 1.35f, 0f), 0.45f, crystalOn);
            order[places[i] - 1] = Target(target, lit, 0f);
        }

        SequencePuzzle sequence = new GameObject("BurgerSequence").AddComponent<SequencePuzzle>();
        sequence.transform.SetParent(root, false);
        Set(sequence, "order", order);
        Sounds(sequence, "pickup", null);

        Gate(50f, sequence);
    }

    /// <summary>Two giant jars with an upright cutting board between them, which sinks to open.</summary>
    private static void Gate(float z, PuzzleSwitch opener)
    {
        foreach (float x in new[] { -6f, 6f })
        {
            GameObject jar = Prop(x < 0f ? "jar_C_large" : "jar_D_large", new Vector3(x, 0f, z), Quaternion.identity, 8f, solid: false);
            FitBox(jar);
        }
        Mover("Gate", "cuttingboard", new Vector3(0f, 2.66f, z), Quaternion.Euler(-90f, 0f, 0f),
            new Vector3(5.4f, 4f, 5.33f), new Vector3(0f, -5.7f, 0f), 7f, opener);
    }

    private static void BuildGoal()
    {
        Vector3 position = new Vector3(1f, 0f, 81f);
        Prop("plate", position, Quaternion.identity, 5f, convex: true);
        GameObject burger = Prop("food_burger", position + Vector3.up * 0.4f, Quaternion.identity, 3.2f);
        Light glow = new GameObject("Glow").AddComponent<Light>();
        glow.transform.SetParent(burger.transform, false);
        glow.transform.position = position + new Vector3(0f, 4.5f, -2f);
        glow.color = crystalOn.color;
        glow.range = 9f;
        glow.intensity = 12f;
        Gem("Star", burger.transform, new Vector3(0f, 1.25f, 0f), 0.2f, crystalOn);

        GameObject canvas = null;
        foreach (GameObject go in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (go.name == "WinCanvas") canvas = go;
        }
        // Mostly clear, so the growing wizard can be seen behind the text.
        canvas.transform.Find("Panel").GetComponent<Image>().color = new Color(0.25f, 0.1f, 0.3f, 0.2f);
        Text text = canvas.transform.Find("WinText").GetComponent<Text>();
        text.text = "YOU GREW!\n<size=36>New spells learned: Lightning [2] and Shockwave [3]</size>";
        text.alignment = TextAnchor.UpperCenter;
        text.rectTransform.offsetMax = new Vector2(0f, -140f);
        Outline outline = text.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0.2f, 0.1f, 0.25f, 0.9f);
        outline.effectDistance = new Vector2(3f, 3f);

        SphereCollider trigger = new GameObject("LevelGoal").AddComponent<SphereCollider>();
        trigger.transform.SetParent(root, false);
        trigger.transform.position = position;
        trigger.isTrigger = true;
        trigger.radius = 3f;
        LevelGoal goal = trigger.gameObject.AddComponent<LevelGoal>();
        Set(goal, "nextSceneName", "TinyWizard");
        Set(goal, "growTo", 1f);
        Set(goal, "winDelay", 4f);
        Set(goal, "winCanvas", canvas);
        Set(goal, "winSFX", Clip("win"));
    }

    // ==================================================================
    // HELPERS
    // ==================================================================

    private static void Group(string name)
    {
        Transform level = root.parent != null ? root.parent : root;
        root = new GameObject(name).transform;
        root.SetParent(level, false);
    }

    private static GameObject Prop(string model, Vector3 position, Quaternion rotation, float scale,
        bool solid = true, bool convex = false)
    {
        GameObject go = new GameObject(model);
        go.transform.SetParent(root, false);
        go.transform.SetPositionAndRotation(position, rotation);
        go.transform.localScale = Vector3.one * scale;

        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}/{model}.fbx");
        GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(asset, go.transform);
        foreach (MeshRenderer renderer in visual.GetComponentsInChildren<MeshRenderer>())
        {
            Material[] materials = new Material[renderer.sharedMaterials.Length];
            for (int i = 0; i < materials.Length; i++) materials[i] = food;
            renderer.sharedMaterials = materials;
            if (!solid) continue;

            MeshCollider collider = renderer.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            collider.convex = convex;
        }
        return go;
    }

    private static void Mover(string name, string model, Vector3 position, Quaternion rotation, Vector3 scale,
        Vector3 openOffset, float speed, PuzzleSwitch opener)
    {
        GameObject go = Prop(model, position, rotation, 1f, solid: false);
        go.name = name;
        go.transform.localScale = scale;
        FitBox(go);
        go.AddComponent<Rigidbody>().isKinematic = true;

        PuzzleMover mover = go.AddComponent<PuzzleMover>();
        Set(mover, "switches", new Object[] { opener });
        Set(mover, "openOffset", openOffset);
        Set(mover, "speed", speed);
    }

    /// <summary>Adds one box collider around the model, measured in the object's own space.</summary>
    private static void FitBox(GameObject go)
    {
        Bounds bounds = default;
        bool first = true;
        foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>())
        {
            Matrix4x4 toLocal = go.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            foreach (Vector3 vertex in filter.sharedMesh.vertices)
            {
                Vector3 point = toLocal.MultiplyPoint3x4(vertex);
                if (first) bounds = new Bounds(point, Vector3.zero);
                else bounds.Encapsulate(point);
                first = false;
            }
        }

        BoxCollider box = go.AddComponent<BoxCollider>();
        box.center = bounds.center;
        box.size = bounds.size;
    }

    private static Bounds WorldBounds(GameObject go)
    {
        Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
        return bounds;
    }

    private static Material Asset(string name, Color color, float glow, Texture2D texture = null)
    {
        string path = $"{MaterialFolder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;

        material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color, mainTexture = texture };
        material.SetFloat("_Smoothness", 0.15f);
        if (glow > 0f)
        {
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            material.SetColor("_EmissionColor", color * glow);
        }
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static AudioClip Clip(string name) =>
        AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Audio/Generated/{name}.wav");

    private static void Sounds(PuzzleSwitch target, string on, string off)
    {
        Set(target, "onSound", Clip(on));
        if (off != null) Set(target, "offSound", Clip(off));
    }

    private static void Set(Object target, string field, object value)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty property = so.FindProperty(field);
        switch (value)
        {
            case int v: property.intValue = v; break;
            case float v: property.floatValue = v; break;
            case string v: property.stringValue = v; break;
            case Vector3 v: property.vector3Value = v; break;
            case Object[] v:
                property.arraySize = v.Length;
                for (int i = 0; i < v.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = v[i];
                break;
            case Object v: property.objectReferenceValue = v; break;
            default: throw new System.ArgumentException($"Unsupported value for {field}: {value}");
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
