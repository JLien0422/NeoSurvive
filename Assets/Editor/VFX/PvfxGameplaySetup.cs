using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

[InitializeOnLoad]
public static class PvfxGameplaySetup
{
    private const string SourceRoot = "Assets/Art/VFX/Sources/PVFX";
    private const string RuntimeRoot = "Assets/Prefabs/VFX/PVFX";
    private const string WeaponAnimationRoot = "Assets/Art/Animations/Objects/Weapons";
    private const string PlayerAnimationRoot = "Assets/Art/Animations/Characters/Player";
    private const string SessionSetupKey = "NeoSurvive.PVFX.Setup.v12";

    [Serializable] private sealed class Manifest
    {
        public string loop_mode;
        public int[] source_size;
        public int[] pivot;
        public Frame[] frames;
    }

    [Serializable] private sealed class Frame
    {
        public Duration duration;
    }

    [Serializable] private sealed class Duration
    {
        public int numerator_ms;
        public int denominator = 1;
    }

    static PvfxGameplaySetup()
    {
        EditorApplication.delayCall += TryBuildMissingSetup;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    [MenuItem("Tools/NeoSurvive/Build Requested PVFX Setup")]
    public static void Build()
    {
        GameObject shieldIdle = BuildEffect(
            "Hacker/DigitalShield/ShieldIdle/Source", "ShieldIdle",
            null, WeaponAnimationRoot, WeaponAnimationRoot, 1f,
            "Hacker/DigitalShield/ShieldIdle/Runtime");
        GameObject smallDeath = BuildEffect("explosions/small-explosion", "SmallExplosion");
        GameObject bigDeath = BuildEffect("explosions/big-explosion", "BigExplosion");
        GameObject hologram = BuildEffect("scifi/hologram-glitch", "HologramGlitch");
        GameObject teleport = BuildEffect("scifi/teleport-beam", "TeleportBeam");
        GameObject dataOptimization = BuildEffect(
            "Hacker/DataOptimization/HackerDataOptimization/Source", "HackerDataOptimization",
            new Vector2(0.5f, 0.5f), WeaponAnimationRoot, WeaponAnimationRoot, 1.25f,
            "Hacker/DataOptimization/HackerDataOptimization/Runtime");
        GameObject cyborgSlash = BuildEffect(
            "Cyborg/LaserSword/CyborgSlash/Source", "CyborgSlash",
            new Vector2(0.5f, 0.5f), WeaponAnimationRoot, WeaponAnimationRoot, 1.4f,
            "Cyborg/LaserSword/CyborgSlash/Runtime");
        GameObject levelUp = BuildEffect(
            "Shared/LevelUp/Source", "PlayerLevelUp",
            null, PlayerAnimationRoot, PlayerAnimationRoot, 1f,
            "Shared/LevelUp/Runtime");

        Assign("Assets/Prefabs/Objects/Weapons/Hacker/DigitalShield.prefab", new[]
        {
            ("chargeVfxPrefab", shieldIdle)
        });
        SetFloat("Assets/Prefabs/Objects/Weapons/Hacker/DigitalShield.prefab", "chargeVfxLifetime", 2.4f);
        SetFloat("Assets/Prefabs/Objects/Weapons/Hacker/DigitalShield.prefab", "chargeVfxScale", 0.54f);

        Assign("Assets/Prefabs/Objects/Weapons/Hacker/DataOptimization.prefab", new[]
        {
            ("startVfxPrefab", null),
            ("middleVfxPrefab", dataOptimization),
            ("endVfxPrefab", null)
        });
        SetFloat("Assets/Prefabs/Objects/Weapons/Hacker/DataOptimization.prefab", "startVfxDuration", 0f);
        SetFloat("Assets/Prefabs/Objects/Weapons/Hacker/DataOptimization.prefab", "vfxScale", 0.7f);

        Assign("Assets/Prefabs/Objects/Weapons/Cyborg/LaserSword.prefab", new[]
        {
            ("sweepPrefab", cyborgSlash),
            ("sweepPrefabEnhanced", cyborgSlash)
        });
        SetFloat("Assets/Prefabs/Objects/Weapons/Cyborg/LaserSword.prefab", "sweepDuration", 0.72f);
        SetFloat("Assets/Prefabs/Objects/Weapons/Cyborg/LaserSword.prefab", "sweepSpawnOffset", 0.2f);
        SetFloat("Assets/Prefabs/Objects/Weapons/Cyborg/LaserSword.prefab", "sweepScale", 1f);

        Assign("Assets/Prefabs/Characters/Player/Hacker.prefab", new[]
        {
            ("levelUpVfxPrefab", levelUp)
        });
        Assign("Assets/Prefabs/Characters/Player/Cyborg.prefab", new[]
        {
            ("levelUpVfxPrefab", levelUp)
        });
        SetFloat("Assets/Prefabs/Characters/Player/Hacker.prefab", "levelUpVfxLifetime", 1.45f);
        SetFloat("Assets/Prefabs/Characters/Player/Hacker.prefab", "levelUpVfxScale", 0.8f);
        SetFloat("Assets/Prefabs/Characters/Player/Cyborg.prefab", "levelUpVfxLifetime", 1.45f);
        SetFloat("Assets/Prefabs/Characters/Player/Cyborg.prefab", "levelUpVfxScale", 0.8f);

        Assign("Assets/Prefabs/Objects/Weapons/Hacker/HologramDecoyGenerator.prefab", new[]
        {
            ("bodyVfxPrefab", hologram),
            ("fieldEndVfxPrefab", teleport),
            ("baseEndVfxPrefab", null)
        });
        SetFloat("Assets/Prefabs/Objects/Weapons/Hacker/HologramDecoyGenerator.prefab", "vfxScale", 0.8f);
        SetFloat("Assets/Prefabs/Objects/Weapons/Hacker/HologramDecoyGenerator.prefab", "bodyVfxScale", 0.8f);
        SetFloat("Assets/Prefabs/Objects/Weapons/Hacker/HologramDecoyGenerator.prefab", "fieldEndLifetime", 0.85f);
        SetFloat("Assets/Prefabs/Objects/Weapons/Hacker/HologramDecoyGenerator.prefab", "baseEndLifetime", 0.85f);

        AssignEnemyDeath("Assets/Prefabs/Characters/Enemy/Basic _Enemy.prefab", smallDeath);
        AssignEnemyDeath("Assets/Prefabs/Characters/Enemy/Shooter_Enemy.prefab", smallDeath);
        AssignEnemyDeath("Assets/Prefabs/Characters/Enemy/Rusher_Enemy.prefab", smallDeath);
        AssignEnemyDeath("Assets/Prefabs/Characters/Enemy/Tanker_Enemy.prefab", bigDeath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[PVFX Setup] Digital Shield, Data Optimization, Hologram Decoy and enemy death VFX are connected.");
    }

    private static void TryBuildMissingSetup()
    {
        if (!EditorApplication.isPlayingOrWillChangePlaymode &&
            !SessionState.GetBool(SessionSetupKey, false) &&
            File.Exists(WeaponAnimationRoot + "/Hacker/DigitalShield/ShieldIdle/Source/manifest.json") &&
            File.Exists(WeaponAnimationRoot + "/Hacker/DataOptimization/HackerDataOptimization/Source/manifest.json") &&
            File.Exists(WeaponAnimationRoot + "/Cyborg/LaserSword/CyborgSlash/Source/manifest.json") &&
            File.Exists(PlayerAnimationRoot + "/Shared/LevelUp/Source/manifest.json"))
        {
            Build();
            SessionState.SetBool(SessionSetupKey, true);
        }
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
            EditorApplication.delayCall += TryBuildMissingSetup;
    }

    private static GameObject BuildEffect(string relativePath, string effectName, Vector2? pivotOverride = null,
        string sourceRoot = SourceRoot, string runtimeRoot = RuntimeRoot, float playbackSpeed = -1f,
        string outputRelativePath = null)
    {
        string sourceFolder = sourceRoot + "/" + relativePath;
        string texturePath = sourceFolder + "/sprite-sheet.png";
        string manifestPath = sourceFolder + "/manifest.json";
        Manifest manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath));
        if (manifest?.frames == null || manifest.frames.Length == 0)
            throw new InvalidDataException("Invalid PVFX manifest: " + manifestPath);

        TextureImporter importer = AssetImporter.GetAtPath(texturePath) as TextureImporter;
        if (importer == null)
        {
            AssetDatabase.ImportAsset(texturePath, ImportAssetOptions.ForceSynchronousImport);
            importer = AssetImporter.GetAtPath(texturePath) as TextureImporter;
        }

        int width = manifest.source_size[0];
        int height = manifest.source_size[1];
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.spritePixelsPerUnit = 32f;

        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
        int sheetHeight = texture != null ? texture.height : Mathf.CeilToInt(manifest.frames.Length / 8f) * height;
        SpriteMetaData[] slices = new SpriteMetaData[manifest.frames.Length];
        Vector2 pivot = pivotOverride ?? new Vector2(
            manifest.pivot[0] / (float)width,
            1f - manifest.pivot[1] / (float)height);
        for (int i = 0; i < slices.Length; i++)
        {
            int row = i / 8;
            slices[i] = new SpriteMetaData
            {
                name = effectName + "_" + i.ToString("D3"),
                rect = new Rect((i % 8) * width, sheetHeight - ((row + 1) * height), width, height),
                alignment = (int)SpriteAlignment.Custom,
                pivot = pivot
            };
        }
        importer.spritesheet = slices;
        importer.SaveAndReimport();

        Sprite[] sprites = AssetDatabase.LoadAllAssetRepresentationsAtPath(texturePath)
            .OfType<Sprite>().OrderBy(sprite => sprite.name).ToArray();
        if (sprites.Length != manifest.frames.Length)
            throw new InvalidDataException($"PVFX slice mismatch: {effectName} ({sprites.Length}/{manifest.frames.Length})");

        string outputFolder = runtimeRoot + "/" + (outputRelativePath ?? relativePath);
        EnsureFolder(outputFolder);
        string clipPath = outputFolder + "/" + effectName + ".anim";
        string controllerPath = outputFolder + "/" + effectName + ".controller";
        string prefabPath = outputFolder + "/" + effectName + ".prefab";

        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
        if (clip == null)
        {
            clip = new AnimationClip { name = effectName, frameRate = 60f };
            AssetDatabase.CreateAsset(clip, clipPath);
        }

        float time = 0f;
        ObjectReferenceKeyframe[] keys = new ObjectReferenceKeyframe[sprites.Length];
        for (int i = 0; i < sprites.Length; i++)
        {
            keys[i] = new ObjectReferenceKeyframe { time = time, value = sprites[i] };
            int denominator = Mathf.Max(1, manifest.frames[i].duration.denominator);
            time += manifest.frames[i].duration.numerator_ms / (1000f * denominator);
        }
        AnimationUtility.SetObjectReferenceCurve(clip,
            EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite"), keys);
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = manifest.loop_mode == "loop";
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip);

        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (controller == null)
            controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        if (controller.layers.Length == 0)
            controller.AddLayer("Base Layer");
        AnimatorStateMachine stateMachine = controller.layers[0].stateMachine;
        AnimatorState state = stateMachine.states.Select(item => item.state).FirstOrDefault(item => item.name == effectName);
        if (state == null) state = stateMachine.AddState(effectName);
        state.motion = clip;
        state.speed = playbackSpeed > 0f ? playbackSpeed : manifest.loop_mode == "loop" ? 0.65f : 1f;
        stateMachine.defaultState = state;
        EditorUtility.SetDirty(controller);

        GameObject root = new GameObject(effectName);
        SpriteRenderer renderer = root.AddComponent<SpriteRenderer>();
        renderer.sprite = sprites[0];
        renderer.sortingOrder = 20;
        root.AddComponent<Animator>().runtimeAnimatorController = controller;
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        UnityEngine.Object.DestroyImmediate(root);
        return AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
    }

    private static void AssignEnemyDeath(string prefabPath, GameObject effect)
    {
        Assign(prefabPath, new[] { ("deathVfxPrefab", effect) });
        SetFloat(prefabPath, "deathVfxLifetime", 1.5f);
    }

    private static void Assign(string prefabPath, (string property, GameObject value)[] values)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            MonoBehaviour[] components = root.GetComponentsInChildren<MonoBehaviour>(true);
            foreach ((string property, GameObject value) in values)
            {
                SerializedProperty found = null;
                SerializedObject owner = null;
                foreach (MonoBehaviour component in components)
                {
                    if (component == null) continue;
                    SerializedObject candidate = new SerializedObject(component);
                    found = candidate.FindProperty(property);
                    if (found != null) { owner = candidate; break; }
                }
                if (found == null) throw new MissingFieldException(prefabPath, property);
                found.objectReferenceValue = value;
                owner.ApplyModifiedPropertiesWithoutUndo();
            }
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void SetFloat(string prefabPath, string property, float value)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            foreach (MonoBehaviour component in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (component == null) continue;
                SerializedObject serialized = new SerializedObject(component);
                SerializedProperty field = serialized.FindProperty(property);
                if (field == null) continue;
                field.floatValue = value;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                return;
            }
            throw new MissingFieldException(prefabPath, property);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void EnsureFolder(string path)
    {
        string current = "Assets";
        foreach (string part in path.Split('/').Skip(1))
        {
            string next = current + "/" + part;
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, part);
            current = next;
        }
    }
}
