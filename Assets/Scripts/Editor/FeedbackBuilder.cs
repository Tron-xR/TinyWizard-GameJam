using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Generates placeholder sounds, particle effects and spell materials, and assigns them.
/// Existing files are kept, so replacing a generated .wav or .prefab with real art under
/// the same name survives a rebuild.
/// </summary>
public static class FeedbackBuilder
{
    private const string AudioFolder = "Assets/Audio/Generated";
    private const string VfxFolder = "Assets/Prefabs/VFX";
    private const string MaterialFolder = "Assets/Materials/Generated";
    private const string EnemyFolder = "Assets/Prefabs/Enemies";
    private const int SampleRate = 22050;

    private static readonly Color Fire = new Color(1f, 0.55f, 0.15f);
    private static readonly Color Bolt = new Color(0.6f, 0.8f, 1f);
    private static readonly Color Blast = new Color(0.8f, 0.6f, 1f);
    private static readonly Color Gold = new Color(1f, 0.85f, 0.35f);
    private static readonly Color Dust = new Color(0.55f, 0.45f, 0.35f);

    public static void Build()
    {
        foreach (string folder in new[] { AudioFolder, VfxFolder, MaterialFolder }) Directory.CreateDirectory(folder);
        AssetDatabase.Refresh();

        BuildSpells();
        BuildEnemies();
        BuildPlayerAndLevel();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }

    // ==================================================================
    // WIRING
    // ==================================================================

    private static void BuildSpells()
    {
        WireSpell(Object.FindFirstObjectByType<AttackSpell>(), "Attack", Fire,
            Sound("attack_cast", 0.25f, 900f, 300f, 0.35f, 9f), Sound("attack_impact", 0.4f, 160f, 50f, 0.7f, 9f));
        LightningSpell lightning = Object.FindFirstObjectByType<LightningSpell>();
        WireSpell(lightning, "Lightning", Bolt,
            Sound("lightning_cast", 0.15f, 1800f, 900f, 0.5f, 14f), Sound("lightning_impact", 0.35f, 2200f, 200f, 0.75f, 11f));
        if (lightning != null) Assign(lightning, "boltMaterial", ParticleMaterial());

        WireSpell(Object.FindFirstObjectByType<ShockwaveSpell>(), "Shockwave", Blast,
            Sound("shockwave_cast", 0.15f, 200f, 500f, 0.2f, 8f), Sound("shockwave_impact", 0.7f, 120f, 35f, 0.35f, 5f, 0.9f),
            90, 11f);

        EditPrefab("Assets/Prefabs/SpellProjectile.prefab", root =>
        {
            Paint(root, "Spell_Attack", Fire);
            if (root.transform.Find("Trail") != null) return;
            GameObject trail = CreateParticles("Trail", Fire, 0, 0.3f, 0.4f, 0.35f, 0f);
            trail.transform.SetParent(root.transform, false);
            ParticleSystem particles = trail.GetComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.loop = true;
            main.stopAction = ParticleSystemStopAction.None;
            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 60f;
            Assign(root.GetComponent<SpellProjectile>(), "trailVFX", particles);
        });
    }

    private static void WireSpell(SpellBase spell, string name, Color color, AudioClip cast, AudioClip impact,
        int impactCount = 50, float impactSpeed = 4f)
    {
        if (spell == null)
        {
            Debug.LogError($"[FeedbackBuilder] No {name} spell in the scene.");
            return;
        }

        // Its own source: footsteps change the pitch of the one on the player.
        AudioSource source = spell.GetComponent<AudioSource>();
        if (source == null) source = spell.gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.volume = 0.6f;

        Assign(spell, "audioSource", source);
        Assign(spell, "castSFX", cast);
        Assign(spell, "impactSFX", impact);
        Assign(spell, "castVFX", Effect($"{name}_Cast", color, 16, 1.5f, 0.3f, 0.35f, 0f));
        Assign(spell, "impactVFX", Effect($"{name}_Impact", color, impactCount, impactSpeed, 0.5f, 0.6f, 0.5f));
    }

    private static void BuildEnemies()
    {
        ParticleSystem hit = Effect("Enemy_Hit", Gold, 16, 3f, 0.25f, 0.3f, 0.5f);
        ParticleSystem death = Effect("Enemy_Death", Dust, 40, 2.5f, 0.6f, 0.8f, -0.1f);
        ParticleSystem attack = Effect("Enemy_Attack", new Color(1f, 0.25f, 0.2f), 16, 2.5f, 0.3f, 0.3f, 0f);

        WireEnemy("Cockroach", 1f, null, hit, death, attack);
        WireEnemy("Spider", 0.7f, null, hit, death, attack);
        WireEnemy("Fly", 1.5f, Buzz("fly_buzz"), hit, death, attack);
    }

    private static void WireEnemy(string name, float pitch, AudioClip loop,
        ParticleSystem hit, ParticleSystem death, ParticleSystem attack)
    {
        string id = name.ToLowerInvariant();
        EditPrefab($"{EnemyFolder}/{name}.prefab", root =>
        {
            EnemyAudioHandler audio = root.GetComponent<EnemyAudioHandler>();
            Assign(audio, "detectionSound", Sound($"{id}_alert", 0.3f, 500f * pitch, 900f * pitch, 0.2f, 6f));
            Assign(audio, "attackSound", Sound($"{id}_attack", 0.25f, 400f * pitch, 150f * pitch, 0.5f, 9f));
            Assign(audio, "hitSound", Sound($"{id}_hit", 0.15f, 700f * pitch, 300f * pitch, 0.5f, 16f));
            Assign(audio, "deathSound", Sound($"{id}_death", 0.6f, 600f * pitch, 80f * pitch, 0.4f, 5f));
            Assign(audio, "idleLoopSound", loop);
            Assign(audio, "chaseLoopSound", loop);

            EnemyVFXHandler vfx = root.GetComponent<EnemyVFXHandler>();
            Assign(vfx, "hitVFXPrefab", hit);
            Assign(vfx, "deathVFXPrefab", death);
            Assign(vfx, "attackVFXPrefab", attack);
        });
    }

    private static void BuildPlayerAndLevel()
    {
        FootstepAudio steps = Object.FindFirstObjectByType<FootstepAudio>();
        if (steps != null)
        {
            SerializedObject so = new SerializedObject(steps);
            SerializedProperty clips = so.FindProperty("defaultSounds.footstepClips");
            clips.arraySize = 3;
            for (int i = 0; i < 3; i++)
                clips.GetArrayElementAtIndex(i).objectReferenceValue =
                    Sound($"footstep_{i + 1}", 0.09f, 240f + 30f * i, 110f, 0.6f, 45f, 0.35f);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        AudioClip pickup = Sound("pickup", 0.35f, 880f, 1760f, 0f, 7f);
        GameObject sparkle = Effect("Pickup", Gold, 24, 2f, 0.25f, 0.6f, -0.2f).gameObject;
        foreach (Collectible orb in Object.FindObjectsByType<Collectible>(FindObjectsSortMode.None))
        {
            Assign(orb, "pickupSFX", pickup);
            Assign(orb, "pickupVFXPrefab", sparkle);
        }

        LevelGoal goal = Object.FindFirstObjectByType<LevelGoal>();
        if (goal != null) Assign(goal, "winSFX", Sound("win", 1.2f, 523f, 1046f, 0f, 2.5f));
    }

    // ==================================================================
    // SOUND
    // ==================================================================

    /// <summary>A decaying pitch sweep mixed with noise.</summary>
    private static AudioClip Sound(string name, float seconds, float fromHz, float toHz, float noise, float decay,
        float volume = 0.6f)
    {
        System.Random random = new System.Random(name.Length * 397 + (int)fromHz);
        int count = (int)(seconds * SampleRate);
        float[] samples = new float[count];
        float phase = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)count;
            phase += 2f * Mathf.PI * Mathf.Lerp(fromHz, toHz, t) / SampleRate;
            float tone = Mathf.Sin(phase) + 0.3f * Mathf.Sin(2f * phase);
            float hiss = (float)random.NextDouble() * 2f - 1f;
            float envelope = Mathf.Min(1f, i / 60f) * Mathf.Exp(-decay * i / SampleRate) * Mathf.Min(1f, (1f - t) * 10f);
            samples[i] = Mathf.Lerp(tone / 1.3f, hiss, noise) * envelope * volume;
        }
        return SaveClip(name, samples);
    }

    /// <summary>Half a second holding whole cycles, so it loops without a click.</summary>
    private static AudioClip Buzz(string name)
    {
        float[] samples = new float[SampleRate / 2];
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)SampleRate;
            float wing = Mathf.Repeat(t * 180f, 1f) * 2f - 1f;
            samples[i] = wing * (0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 20f * t)) * 0.25f;
        }
        return SaveClip(name, samples);
    }

    private static AudioClip SaveClip(string name, float[] samples)
    {
        string path = $"{AudioFolder}/{name}.wav";
        AudioClip existing = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        if (existing != null) return existing;

        using (BinaryWriter writer = new BinaryWriter(File.Create(path)))
        {
            int bytes = samples.Length * 2;
            writer.Write("RIFF".ToCharArray());
            writer.Write(36 + bytes);
            writer.Write("WAVEfmt ".ToCharArray());
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(SampleRate);
            writer.Write(SampleRate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write("data".ToCharArray());
            writer.Write(bytes);
            foreach (float sample in samples) writer.Write((short)(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue));
        }

        AssetDatabase.ImportAsset(path);
        return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    }

    // ==================================================================
    // PARTICLES + MATERIALS
    // ==================================================================

    private static ParticleSystem Effect(string name, Color color, int count, float speed, float size,
        float lifetime, float gravity)
    {
        string path = $"{VfxFolder}/{name}.prefab";
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            GameObject go = CreateParticles(name, color, count, speed, size, lifetime, gravity);
            prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
        }
        return prefab.GetComponent<ParticleSystem>();
    }

    private static GameObject CreateParticles(string name, Color color, int count, float speed, float size,
        float lifetime, float gravity)
    {
        GameObject go = new GameObject(name, typeof(ParticleSystem));
        ParticleSystem particles = go.GetComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = particles.main;
        main.duration = 0.5f;
        main.loop = false;
        main.startColor = color;
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.5f, lifetime);
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        ParticleSystem.EmissionModule emission = particles.emission;
        emission.rateOverTime = 0f;
        if (count > 0) emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

        ParticleSystem.ShapeModule shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.1f;

        ParticleSystem.SizeOverLifetimeModule shrink = particles.sizeOverLifetime;
        shrink.enabled = true;
        shrink.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        go.GetComponent<ParticleSystemRenderer>().sharedMaterial = ParticleMaterial();
        return go;
    }

    private static Material ParticleMaterial()
    {
        string path = $"{MaterialFolder}/Particle_Glow.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;

        material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
        material.SetTexture("_BaseMap", AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd"));
        material.SetFloat("_Surface", 1f);
        // The built-in sprite is premultiplied; plain alpha blending gives it dark rims.
        material.SetFloat("_Blend", 1f);
        material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
        material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.SetOverrideTag("RenderType", "Transparent");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static void Paint(GameObject root, string materialName, Color color)
    {
        string path = $"{MaterialFolder}/{materialName}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 0.5f);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            AssetDatabase.CreateAsset(material, path);
        }
        root.GetComponentInChildren<MeshRenderer>().sharedMaterial = material;
    }

    // ==================================================================
    // HELPERS
    // ==================================================================

    private static void EditPrefab(string path, System.Action<GameObject> edit)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
        {
            Debug.LogError($"[FeedbackBuilder] Missing prefab {path}");
            return;
        }
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        edit(root);
        PrefabUtility.SaveAsPrefabAsset(root, path);
        PrefabUtility.UnloadPrefabContents(root);
    }

    private static void Assign(Object target, string field, Object value)
    {
        SerializedObject so = new SerializedObject(target);
        so.FindProperty(field).objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
