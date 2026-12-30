using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds the wizard as low-poly meshes and saves them as one prefab. Edit the shapes or
/// colours here, then run "Tiny Wizard/Build Wizard Model"; every scene picks the change up.
/// Forward is +Z and the feet stand at y = 0. The clips in <see cref="AnimatorSetupHelper"/>
/// animate the parts by name: body, head, hat, armL, armR, footL, footR.
/// </summary>
public static class WizardModelBuilder
{
    public const string PrefabPath = "Assets/Prefabs/Player/Wizard.prefab";
    private const string MeshPath = "Assets/Prefabs/Player/WizardMeshes.asset";
    private const string MaterialFolder = "Assets/Materials/Generated";
    private const int Sides = 14;

    private struct Ring
    {
        public Vector3 center;
        public float rx, rz;
        public Quaternion tilt;
    }

    /// <summary>One mesh with a submesh per material, in the order the materials are first used.</summary>
    private class Part
    {
        public readonly List<Vector3> vertices = new List<Vector3>();
        public readonly List<Material> materials = new List<Material>();
        public readonly List<List<int>> triangles = new List<List<int>>();

        public List<int> Use(Material material)
        {
            int index = materials.IndexOf(material);
            if (index < 0)
            {
                index = materials.Count;
                materials.Add(material);
                triangles.Add(new List<int>());
            }
            return triangles[index];
        }
    }

    [MenuItem("Tiny Wizard/Build Wizard Model")]
    public static GameObject Build()
    {
        Material robe = Paint("Wizard_Robe", new Color(0.45f, 0.24f, 0.85f));
        Material cape = Paint("Wizard_Cape", new Color(0.95f, 0.32f, 0.5f));
        Material gold = Paint("Wizard_Gold", new Color(1f, 0.76f, 0.2f));
        Material skin = Paint("Wizard_Skin", new Color(1f, 0.76f, 0.6f));
        Material hair = Paint("Wizard_Hair", new Color(0.97f, 0.96f, 1f));
        Material boot = Paint("Wizard_Boot", new Color(0.5f, 0.27f, 0.2f));
        Material steel = Paint("Wizard_Steel", new Color(0.74f, 0.79f, 0.88f), 0f, 0.5f);
        Material eye = Paint("Wizard_Eye", new Color(0.12f, 0.09f, 0.25f), 0f, 0.6f);
        Material magic = Paint("Wizard_Magic", new Color(0.25f, 0.95f, 1f), 1.2f);

        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/Player"))
            AssetDatabase.CreateFolder("Assets/Prefabs", "Player");

        GameObject root = new GameObject("Wizard");
        List<Mesh> meshes = new List<Mesh>();

        // The robe comes first: PlayerHealth flashes the first material of the body.
        Part body = new Part();
        Loft(body, robe, R(0.3f, 0.72f), R(0.5f, 0.64f), R(0.85f, 0.5f), R(1.2f, 0.4f), R(1.38f, 0.26f));
        Loft(body, gold, R(0.25f, 0.74f), R(0.29f, 0.78f), R(0.38f, 0.74f), R(0.4f, 0.67f));
        Loft(body, gold, R(0.76f, 0.5f), R(0.77f, 0.57f), R(0.87f, 0.54f), R(0.88f, 0.46f));
        Loft(body, cape, R(0.98f, 0.54f), R(1f, 0.6f), R(1.15f, 0.52f), R(1.34f, 0.32f));
        Star(body, gold, new Vector3(0f, 0.82f, 0.55f), Quaternion.identity, 0.15f, 0.06f);
        Add(root, "body", Vector3.zero, body, meshes);

        Part head = new Part();
        Blob(head, skin, Vector3.zero, new Vector3(0.52f, 0.48f, 0.48f));
        Blob(head, hair, new Vector3(0f, -0.04f, -0.12f), new Vector3(0.56f, 0.5f, 0.46f));
        Blob(head, skin, new Vector3(0f, -0.06f, 0.5f), new Vector3(0.12f, 0.1f, 0.12f));
        // Beard: a full bib that narrows to a tip curling forward.
        Loft(head, hair,
            At(0f, -0.95f, 0.5f, 0.03f), At(0f, -0.8f, 0.45f, 0.14f), At(0f, -0.55f, 0.38f, 0.28f, 0.2f),
            At(0f, -0.3f, 0.28f, 0.4f, 0.27f), At(0f, -0.12f, 0.2f, 0.44f, 0.27f));
        foreach (float side in new[] { -1f, 1f })
        {
            Blob(head, eye, new Vector3(0.19f * side, 0.06f, 0.43f), new Vector3(0.085f, 0.13f, 0.06f));
            Blob(head, magic, new Vector3(0.175f * side, 0.09f, 0.475f), new Vector3(0.045f, 0.06f, 0.035f));
            Blob(head, skin, new Vector3(0.54f * side, -0.02f, 0.05f), new Vector3(0.08f, 0.13f, 0.1f));
            Blob(head, hair, new Vector3(0.15f * side, -0.17f, 0.47f), new Vector3(0.19f, 0.075f, 0.09f),
                Quaternion.Euler(0f, 0f, -18f * side));
            Blob(head, hair, new Vector3(0.2f * side, 0.235f, 0.45f), new Vector3(0.13f, 0.045f, 0.06f),
                Quaternion.Euler(0f, 0f, -12f * side));
        }
        Add(root, "head", new Vector3(0f, 1.72f, 0.04f), head, meshes);

        Part hat = new Part();
        Loft(hat, robe,
            At(0f, 0f, 0f, 0.5f), At(0f, -0.06f, 0f, 0.86f), At(0f, -0.01f, 0f, 0.9f),
            At(0f, 0.05f, 0f, 0.76f), At(0f, 0.09f, 0f, 0.5f));
        Loft(hat, robe,
            At(0f, 0.06f, 0f, 0.56f), At(0f, 0.4f, 0f, 0.44f), Bent(0.02f, 0.78f, -0.05f, 0.31f, 12f),
            Bent(0.06f, 1.08f, -0.18f, 0.2f, 35f), Bent(0.11f, 1.24f, -0.4f, 0.12f, 75f),
            Bent(0.15f, 1.2f, -0.62f, 0.05f, 110f));
        Loft(hat, gold, At(0f, 0.08f, 0f, 0.55f), At(0f, 0.09f, 0f, 0.6f), At(0f, 0.23f, 0f, 0.555f), At(0f, 0.24f, 0f, 0.48f));
        Star(hat, gold, new Vector3(0f, 0.5f, 0.42f), Quaternion.Euler(-18f, 0f, 0f), 0.2f, 0.08f);
        Star(hat, gold, new Vector3(0f, 0.52f, -0.42f), Quaternion.Euler(18f, 0f, 0f), 0.2f, 0.08f);
        Star(hat, gold, new Vector3(0.15f, 1.18f, -0.65f), Quaternion.identity, 0.14f, 0.07f);
        // Tipped back so the brim clears the eyes.
        for (int i = 0; i < hat.vertices.Count; i++) hat.vertices[i] = Quaternion.Euler(-9f, 0f, 0f) * hat.vertices[i];
        Add(root, "hat", new Vector3(0f, 2.06f, 0f), hat, meshes);

        foreach (float side in new[] { -1f, 1f })
        {
            // Offset from the shoulder; wide enough for the staff to clear the brim.
            Vector3 hand = new Vector3(0.52f * side, -0.36f, 0.32f);
            Quaternion along = Quaternion.FromToRotation(Vector3.up, hand);
            Part arm = new Part();
            Loft(arm, robe, On(Vector3.zero, along, 0.14f), On(hand * 0.45f, along, 0.17f), On(hand * 0.85f, along, 0.23f));
            Loft(arm, gold, On(hand * 0.8f, along, 0.22f), On(hand * 0.82f, along, 0.26f), On(hand * 0.92f, along, 0.265f), On(hand * 0.93f, along, 0.2f));
            Blob(arm, skin, hand * 1.1f, Vector3.one * 0.15f);
            if (side > 0f) Fork(arm, hand * 1.1f + Vector3.forward * 0.1f, steel, gold, magic);
            Add(root, side > 0f ? "armR" : "armL", new Vector3(0.36f * side, 1.2f, 0.05f), arm, meshes);

            Part foot = new Part();
            Loft(foot, boot, At(0f, -0.3f, 0f, 0.17f), At(0f, 0f, 0f, 0.15f));
            Blob(foot, boot, new Vector3(0f, -0.3f, 0.2f), new Vector3(0.2f, 0.15f, 0.36f));
            Add(root, side > 0f ? "footR" : "footL", new Vector3(0.28f * side, 0.45f, 0.12f), foot, meshes);
        }

        AssetDatabase.CreateAsset(meshes[0], MeshPath);
        for (int i = 1; i < meshes.Count; i++) AssetDatabase.AddObjectToAsset(meshes[i], MeshPath);

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        return prefab;
    }

    /// <summary>The staff is a kitchen fork with a glowing gem between the prongs.</summary>
    private static void Fork(Part part, Vector3 grip, Material steel, Material gold, Material magic)
    {
        Ring P(float x, float y, float rx, float rz) => At(grip.x + x, grip.y + y, grip.z, rx, rz);

        Loft(part, steel, P(0f, -0.72f, 0.05f, 0.04f), P(0f, -0.62f, 0.075f, 0.05f), P(0f, -0.2f, 0.05f, 0.04f),
            P(0f, 0.75f, 0.045f, 0.04f), P(0f, 0.92f, 0.16f, 0.045f), P(0f, 1.05f, 0.24f, 0.045f), P(0f, 1.12f, 0.25f, 0.04f));
        foreach (float x in new[] { -0.2f, 0.2f })
            Loft(part, steel, P(x, 1.08f, 0.05f, 0.04f), P(x * 1.1f, 1.35f, 0.045f, 0.035f), P(x, 1.62f, 0.015f, 0.015f));
        Loft(part, gold, P(0f, 0.68f, 0.05f, 0.05f), P(0f, 0.7f, 0.085f, 0.075f), P(0f, 0.78f, 0.085f, 0.075f), P(0f, 0.8f, 0.05f, 0.05f));
        Loft(part, magic, 6, P(0f, 1.14f, 0.01f, 0.01f), P(0f, 1.32f, 0.12f, 0.1f), P(0f, 1.52f, 0.01f, 0.01f));
    }

    // ==================================================================
    // SHAPES
    // ==================================================================

    private static Ring R(float y, float radius) => At(0f, y, 0f, radius, radius * 0.88f);

    private static Ring At(float x, float y, float z, float rx, float rz = -1f) =>
        new Ring { center = new Vector3(x, y, z), rx = rx, rz = rz < 0f ? rx : rz, tilt = Quaternion.identity };

    /// <summary>A ring whose axis leans back by the given angle.</summary>
    private static Ring Bent(float x, float y, float z, float radius, float back) =>
        On(new Vector3(x, y, z), Quaternion.Euler(-back, 0f, 0f), radius);

    private static Ring On(Vector3 center, Quaternion tilt, float radius) =>
        new Ring { center = center, rx = radius, rz = radius, tilt = tilt };

    private static void Loft(Part part, Material material, params Ring[] rings) => Loft(part, material, Sides, rings);

    /// <summary>
    /// Skins a closed tube over the rings, first to last along their axis. Vertices are shared
    /// inside a loft, so it shades softly; separate lofts meet at a hard edge.
    /// </summary>
    private static void Loft(Part part, Material material, int sides, params Ring[] rings)
    {
        List<int> triangles = part.Use(material);
        int start = part.vertices.Count;
        foreach (Ring ring in rings) AddRing(part, ring, sides);

        for (int r = 0; r < rings.Length - 1; r++)
        {
            for (int s = 0; s < sides; s++)
            {
                int a = start + r * sides + s;
                int b = start + r * sides + (s + 1) % sides;
                triangles.AddRange(new[] { a, a + sides, b + sides, a, b + sides, b });
            }
        }

        Cap(part, triangles, rings[0], sides, false);
        Cap(part, triangles, rings[rings.Length - 1], sides, true);
    }

    private static void AddRing(Part part, Ring ring, int sides)
    {
        for (int s = 0; s < sides; s++)
        {
            float angle = s * Mathf.PI * 2f / sides;
            part.vertices.Add(ring.center + ring.tilt * new Vector3(Mathf.Cos(angle) * ring.rx, 0f, Mathf.Sin(angle) * ring.rz));
        }
    }

    private static void Cap(Part part, List<int> triangles, Ring ring, int sides, bool top)
    {
        int start = part.vertices.Count;
        AddRing(part, ring, sides);
        for (int s = 1; s < sides - 1; s++)
        {
            triangles.AddRange(top
                ? new[] { start, start + s + 1, start + s }
                : new[] { start, start + s, start + s + 1 });
        }
    }

    private static void Blob(Part part, Material material, Vector3 center, Vector3 radius, Quaternion? turn = null)
    {
        const int Rows = 8;
        int first = part.vertices.Count;
        Ring[] rings = new Ring[Rows + 1];
        for (int i = 0; i <= Rows; i++)
        {
            float angle = Mathf.PI * i / Rows;
            float width = Mathf.Max(Mathf.Sin(angle), 0.02f);
            rings[i] = At(0f, -Mathf.Cos(angle) * radius.y, 0f, width * radius.x, width * radius.z);
        }
        Loft(part, material, rings);
        for (int i = first; i < part.vertices.Count; i++)
            part.vertices[i] = center + (turn ?? Quaternion.identity) * part.vertices[i];
    }

    /// <summary>A five-pointed star, puffed on both faces, upright in the XY plane.</summary>
    private static void Star(Part part, Material material, Vector3 center, Quaternion turn, float radius, float depth)
    {
        List<int> triangles = part.Use(material);
        Vector3 Corner(int i)
        {
            float angle = Mathf.PI * (0.5f + i / 5f);
            float reach = i % 2 == 0 ? radius : radius * 0.5f;
            return new Vector3(Mathf.Cos(angle) * reach, Mathf.Sin(angle) * reach, 0f);
        }

        for (int i = 0; i < 10; i++)
        {
            foreach (float face in new[] { 1f, -1f })
            {
                int start = part.vertices.Count;
                part.vertices.Add(center + turn * new Vector3(0f, 0f, depth * face));
                part.vertices.Add(center + turn * Corner(i));
                part.vertices.Add(center + turn * Corner(i + 1));
                triangles.AddRange(face > 0f ? new[] { start, start + 1, start + 2 } : new[] { start, start + 2, start + 1 });
            }
        }
    }

    private static void Add(GameObject root, string name, Vector3 position, Part part, List<Mesh> meshes)
    {
        Mesh mesh = new Mesh { name = name, subMeshCount = part.materials.Count };
        mesh.SetVertices(part.vertices);
        for (int i = 0; i < part.triangles.Count; i++) mesh.SetTriangles(part.triangles[i], i);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        meshes.Add(mesh);

        GameObject child = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        child.transform.SetParent(root.transform, false);
        child.transform.localPosition = position;
        child.GetComponent<MeshFilter>().sharedMesh = mesh;
        child.GetComponent<MeshRenderer>().sharedMaterials = part.materials.ToArray();
    }

    private static Material Paint(string name, Color color, float glow = 0f, float smoothness = 0.15f)
    {
        string path = $"{MaterialFolder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }

        material.color = color;
        material.SetFloat("_Smoothness", smoothness);
        if (glow > 0f)
        {
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            material.SetColor("_EmissionColor", color * glow);
        }
        EditorUtility.SetDirty(material);
        return material;
    }
}
