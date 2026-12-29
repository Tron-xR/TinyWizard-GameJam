using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

public class SpellSetupWindow : EditorWindow
{
    [MenuItem("Tools/Spell System Setup")]
    public static void ShowWindow()
    {
        GetWindow<SpellSetupWindow>("Spell System Setup");
    }

    private void OnGUI()
    {
        GUILayout.Label("Step 1: Spell Manager", EditorStyles.boldLabel);
        if (GUILayout.Button("Add SpellManager to Player"))
        {
            SetupSpellManager();
        }

        GUILayout.Space(10);
        GUILayout.Label("Step 2: Spell Child Objects", EditorStyles.boldLabel);
        if (GUILayout.Button("Create Spell Child Objects"))
        {
            CreateSpellObjects();
        }

        GUILayout.Space(10);
        GUILayout.Label("Step 3: CastOrigin on Model", EditorStyles.boldLabel);
        if (GUILayout.Button("Create CastOrigin on Model"))
        {
            CreateCastOrigin();
        }

        GUILayout.Space(10);
        GUILayout.Label("Step 4: Create Prefabs", EditorStyles.boldLabel);
        if (GUILayout.Button("Create All Prefabs"))
        {
            CreateAllPrefabs();
        }

        GUILayout.Space(10);
        GUILayout.Label("Step 5: Assign Prefabs to Spells", EditorStyles.boldLabel);
        if (GUILayout.Button("Assign Prefabs to Spell Objects"))
        {
            AssignPrefabsToSpells();
        }

        GUILayout.Space(10);
        GUILayout.Label("Status", EditorStyles.boldLabel);

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            EditorGUILayout.HelpBox("Player found.", MessageType.Info);

            SpellManager sm = player.GetComponent<SpellManager>();
            EditorGUILayout.LabelField("SpellManager:", sm != null ? "OK" : "Missing");

            Transform castOrigin = player.transform.Find("Model Cube/CastOrigin");
            if (castOrigin == null) castOrigin = player.transform.Find("CastOrigin");
            EditorGUILayout.LabelField("CastOrigin:", castOrigin != null ? "OK" : "Missing");

            Animator anim = player.GetComponent<Animator>();
            EditorGUILayout.LabelField("Animator:", anim != null ? "OK" : "Missing");

            if (sm != null)
            {
                SerializedObject so = new SerializedObject(sm);
                SerializedProperty spellList = so.FindProperty("spells");
                if (spellList != null) EditorGUILayout.LabelField("Spell Count:", spellList.arraySize.ToString());
                if (so.FindProperty("castOrigin").objectReferenceValue != null) EditorGUILayout.LabelField("castOrigin ref:", "Set");
                if (so.FindProperty("playerAnimator").objectReferenceValue != null) EditorGUILayout.LabelField("playerAnimator ref:", "Set");
            }
        }
        else
        {
            EditorGUILayout.HelpBox("No player found with 'Player' tag.", MessageType.Warning);
        }

        UnityEngine.GameObject projPrefab = AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/Prefabs/SpellProjectile.prefab");
        EditorGUILayout.LabelField("SpellProjectile prefab:", projPrefab != null ? "OK" : "Missing");
    }

    private void SetupSpellManager()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null)
        {
            Debug.LogError("No GameObject with 'Player' tag found.");
            return;
        }

        SpellManager sm = player.GetComponent<SpellManager>();
        if (sm == null)
            sm = player.AddComponent<SpellManager>();

        PlayerInputRouter router = player.GetComponent<PlayerInputRouter>();
        Animator anim = player.GetComponent<Animator>();

        // The cast direction comes from the camera pivot, which lives outside the
        // player, so it is found here rather than by a runtime search.
        Transform cameraPivot = Camera.main != null
            ? Camera.main.transform.parent
            : null;

        SerializedObject so = new SerializedObject(sm);
        if (router != null)
            so.FindProperty("input").objectReferenceValue = router;
        if (anim != null)
            so.FindProperty("playerAnimator").objectReferenceValue = anim;
        if (cameraPivot != null)
            so.FindProperty("castDirectionSource").objectReferenceValue = cameraPivot;
        so.ApplyModifiedProperties();

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("SpellManager added to Player with references!");
    }

    private void CreateSpellObjects()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null) return;

        SpellManager sm = player.GetComponent<SpellManager>();
        if (sm == null) return;

        string[] spellNames = { "AttackSpell", "LightningSpell", "ShockwaveSpell" };
        System.Type[] spellTypes = { typeof(AttackSpell), typeof(LightningSpell), typeof(ShockwaveSpell) };

        SerializedObject so = new SerializedObject(sm);
        SerializedProperty spellList = so.FindProperty("spells");
        spellList.ClearArray();

        for (int i = 0; i < spellNames.Length; i++)
        {
            Transform existing = player.transform.Find(spellNames[i]);
            GameObject spellGO;
            if (existing != null)
                spellGO = existing.gameObject;
            else
            {
                spellGO = new GameObject(spellNames[i]);
                spellGO.transform.SetParent(player.transform);
                spellGO.transform.localPosition = Vector3.zero;
                spellGO.transform.localRotation = Quaternion.identity;
            }

            Component comp = spellGO.GetComponent(spellTypes[i]);
            if (comp == null)
                comp = spellGO.AddComponent(spellTypes[i]);

            spellList.InsertArrayElementAtIndex(i);
            spellList.GetArrayElementAtIndex(i).objectReferenceValue = comp;
        }

        so.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("Spell child objects created and assigned!");
    }

    private void CreateCastOrigin()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null) return;

        Transform modelCube = player.transform.Find("Model Cube");
        if (modelCube == null)
        {
            Debug.LogError("No 'Model Cube' child found on Player.");
            return;
        }

        Transform existing = modelCube.Find("CastOrigin");
        if (existing == null)
        {
            GameObject castOrigin = new GameObject("CastOrigin");
            castOrigin.transform.SetParent(modelCube);
            castOrigin.transform.localPosition = new Vector3(0, 0.75f, 0.5f);
            castOrigin.transform.localRotation = Quaternion.identity;
        }

        SpellManager sm = player.GetComponent<SpellManager>();
        if (sm != null)
        {
            SerializedObject so = new SerializedObject(sm);
            so.FindProperty("castOrigin").objectReferenceValue = modelCube.Find("CastOrigin");
            so.ApplyModifiedProperties();
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("CastOrigin created on Model Cube!");
    }

    private void CreateAllPrefabs()
    {
        EnsurePrefabDirectory();
        CreateSpellProjectilePrefab();
        AssetDatabase.Refresh();
        Debug.Log("All prefabs created!");
    }

    private void EnsurePrefabDirectory()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
            AssetDatabase.CreateFolder("Assets", "Prefabs");
    }

    private void CreateSpellProjectilePrefab()
    {
        string path = "Assets/Prefabs/SpellProjectile.prefab";
        UnityEngine.GameObject existing = AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(path);
        if (existing != null)
            AssetDatabase.DeleteAsset(path);

        UnityEngine.GameObject go = UnityEngine.GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "SpellProjectile";
        Object.DestroyImmediate(go.GetComponent<Collider>());

        go.AddComponent<SpellProjectile>();

        go.transform.localScale = Vector3.one * 0.3f;

        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        Debug.Log("Created SpellProjectile.prefab");
    }

    private void AssignPrefabsToSpells()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null) return;

        AttackSpell attack = player.GetComponentInChildren<AttackSpell>();

        UnityEngine.GameObject projPrefab = AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/Prefabs/SpellProjectile.prefab");

        if (attack != null && projPrefab != null)
        {
            SerializedObject so = new SerializedObject(attack);
            so.FindProperty("projectilePrefab").objectReferenceValue = projPrefab;
            so.ApplyModifiedProperties();
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("Prefab references assigned to spell objects!");
    }
}
