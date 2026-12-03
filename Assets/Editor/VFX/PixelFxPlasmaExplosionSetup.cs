using System;
using System.IO;
using System.Linq;
using NeoSurvive.Weapon;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

[InitializeOnLoad]
public static class PixelFxPlasmaExplosionSetup
{
    private const string SourceRoot = "Assets/Art/VFX/Sources/PixelFX/explosions/plasma-explosion";
    private const string RuntimeRoot = "Assets/Prefabs/VFX/PixelFX/explosions/plasma-explosion";
    private const string ProjectilePath = "Assets/Prefabs/Objects/Weapons/Hacker/Projectiles/EMPGrenadeProjectile.prefab";
    private const string SessionKey = "NeoSurvive.PixelFX.PlasmaExplosion.v1";

    [Serializable] private sealed class Manifest { public Frame[] frames; }
    [Serializable] private sealed class Frame { public FrameRect frame; public int duration; }
    [Serializable] private sealed class FrameRect { public int x; public int y; public int w; public int h; }

    static PixelFxPlasmaExplosionSetup() => EditorApplication.delayCall += TryBuild;

    [MenuItem("Tools/NeoSurvive/Build Plasma Explosion")]
    public static void Build()
    {
        EnsureFolder(RuntimeRoot);
        string texturePath = SourceRoot + "/sheet.png";
        Manifest manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(SourceRoot + "/sheet.json"));
        if (manifest?.frames == null || manifest.frames.Length == 0)
            throw new InvalidDataException("Invalid Plasma Explosion manifest.");

        AssetDatabase.ImportAsset(texturePath, ImportAssetOptions.ForceSynchronousImport);
        TextureImporter importer = AssetImporter.GetAtPath(texturePath) as TextureImporter;
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
        if (importer == null || texture == null)
            throw new InvalidDataException("Plasma Explosion texture import failed.");

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.spritePixelsPerUnit = 100f;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.spritesheet = manifest.frames.Select((item, index) => new SpriteMetaData
        {
            name = "PlasmaExplosion_" + index.ToString("D3"),
            rect = new Rect(item.frame.x, texture.height - item.frame.y - item.frame.h, item.frame.w, item.frame.h),
            alignment = (int)SpriteAlignment.Center,
            pivot = new Vector2(0.5f, 0.5f)
        }).ToArray();
        importer.SaveAndReimport();

        Sprite[] sprites = AssetDatabase.LoadAllAssetRepresentationsAtPath(texturePath)
            .OfType<Sprite>().OrderBy(sprite => sprite.name).ToArray();
        AnimationClip clip = new AnimationClip { name = "PlasmaExplosion", frameRate = 30f };
        ObjectReferenceKeyframe[] keys = new ObjectReferenceKeyframe[sprites.Length];
        float time = 0f;
        for (int i = 0; i < sprites.Length; i++)
        {
            keys[i] = new ObjectReferenceKeyframe { time = time, value = sprites[i] };
            time += Mathf.Max(1, manifest.frames[i].duration) / 1000f;
        }
        AnimationUtility.SetObjectReferenceCurve(clip,
            EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite"), keys);
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        string clipPath = RuntimeRoot + "/PlasmaExplosion.anim";
        AssetDatabase.DeleteAsset(clipPath);
        AssetDatabase.CreateAsset(clip, clipPath);
        string controllerPath = RuntimeRoot + "/PlasmaExplosion.controller";
        AssetDatabase.DeleteAsset(controllerPath);
        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPathWithClip(controllerPath, clip);

        GameObject root = new GameObject("PlasmaExplosion", typeof(SpriteRenderer), typeof(Animator));
        root.transform.localScale = Vector3.one * 1.15f;
        SpriteRenderer renderer = root.GetComponent<SpriteRenderer>();
        renderer.sprite = sprites[0];
        renderer.sortingOrder = 20;
        root.GetComponent<Animator>().runtimeAnimatorController = controller;
        string prefabPath = RuntimeRoot + "/PlasmaExplosion.prefab";
        AssetDatabase.DeleteAsset(prefabPath);
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        UnityEngine.Object.DestroyImmediate(root);

        GameObject projectile = PrefabUtility.LoadPrefabContents(ProjectilePath);
        SerializedObject serializedProjectile = new SerializedObject(projectile.GetComponent<EMPGrenadeProjectile>());
        serializedProjectile.FindProperty("explosionEffectPrefab").objectReferenceValue = prefab;
        serializedProjectile.FindProperty("explosionEffectLifetime").floatValue = time + 0.05f;
        serializedProjectile.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(projectile, ProjectilePath);
        PrefabUtility.UnloadPrefabContents(projectile);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[PixelFX] Plasma Explosion ready: {sprites.Length} frames, {time:F2}s.");
    }

    private static void TryBuild()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(SessionKey, false)) return;
        if (!File.Exists(SourceRoot + "/sheet.png") || !File.Exists(SourceRoot + "/sheet.json")) return;
        Build();
        SessionState.SetBool(SessionKey, true);
    }

    private static void EnsureFolder(string path)
    {
        string current = "Assets";
        foreach (string part in path.Substring("Assets/".Length).Split('/'))
        {
            string next = current + "/" + part;
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, part);
            current = next;
        }
    }
}
