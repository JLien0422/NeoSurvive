using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.UI;

[InitializeOnLoad]
public static class PixelFxTransitionSetup
{
    private const string SourceRoot = "Assets/Art/VFX/Sources/PixelFX/transitions";
    private const string RuntimeRoot = "Assets/Resources/VFX/Transitions";
    private const string SessionKey = "NeoSurvive.PixelFX.Transitions.v2";

    [Serializable] private sealed class Manifest { public Frame[] frames; }
    [Serializable] private sealed class Frame { public FrameRect frame; public int duration; }
    [Serializable] private sealed class FrameRect { public int x; public int y; public int w; public int h; }

    static PixelFxTransitionSetup() => EditorApplication.delayCall += TryBuild;

    [MenuItem("Tools/NeoSurvive/Build PixelFX Scene Transitions")]
    public static void Build()
    {
        EnsureFolder(RuntimeRoot);
        AnimationClip crtOff = BuildClip("crt-off", "CrtOff");
        AnimationClip glitch = BuildClip("glitch-wipe", "GlitchWipe");
        AnimationClip shatter = BuildClip("shatter-wipe", "ShatterWipe");
        AnimatorController controller = BuildController(crtOff, glitch, shatter);
        BuildPrefab(controller);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[PixelFX] CRT off, glitch and shatter scene transitions are ready.");
    }

    private static void TryBuild()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(SessionKey, false)) return;
        if (!File.Exists(SourceRoot + "/crt-off/manifest.json") ||
            !File.Exists(SourceRoot + "/glitch-wipe/manifest.json") ||
            !File.Exists(SourceRoot + "/shatter-wipe/manifest.json")) return;
        Build();
        SessionState.SetBool(SessionKey, true);
    }

    private static AnimationClip BuildClip(string folderName, string stateName)
    {
        string folder = SourceRoot + "/" + folderName;
        string texturePath = folder + "/sprite-sheet.png";
        Manifest manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(folder + "/manifest.json"));
        if (manifest?.frames == null || manifest.frames.Length == 0)
            throw new InvalidDataException("Invalid PixelFX manifest: " + folderName);

        AssetDatabase.ImportAsset(texturePath, ImportAssetOptions.ForceSynchronousImport);
        TextureImporter importer = AssetImporter.GetAtPath(texturePath) as TextureImporter;
        if (importer == null) throw new InvalidDataException("Texture importer missing: " + texturePath);

        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.spritesheet = manifest.frames.Select((item, index) => new SpriteMetaData
        {
            name = stateName + "_" + index.ToString("D3"),
            rect = new Rect(item.frame.x, texture.height - item.frame.y - item.frame.h, item.frame.w, item.frame.h),
            alignment = (int)SpriteAlignment.Center,
            pivot = new Vector2(0.5f, 0.5f)
        }).ToArray();
        importer.SaveAndReimport();

        Sprite[] sprites = AssetDatabase.LoadAllAssetRepresentationsAtPath(texturePath)
            .OfType<Sprite>().OrderBy(sprite => sprite.name).ToArray();
        string clipPath = RuntimeRoot + "/" + stateName + ".anim";
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
        if (clip == null)
        {
            clip = new AnimationClip { name = stateName, frameRate = 30f };
            AssetDatabase.CreateAsset(clip, clipPath);
        }

        float time = 0f;
        ObjectReferenceKeyframe[] keys = new ObjectReferenceKeyframe[sprites.Length];
        for (int i = 0; i < sprites.Length; i++)
        {
            keys[i] = new ObjectReferenceKeyframe { time = time, value = sprites[i] };
            time += Mathf.Max(1, manifest.frames[i].duration) / 1000f;
        }
        AnimationUtility.SetObjectReferenceCurve(clip,
            EditorCurveBinding.PPtrCurve(string.Empty, typeof(Image), "m_Sprite"), keys);
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    private static AnimatorController BuildController(AnimationClip crtOff, AnimationClip glitch, AnimationClip shatter)
    {
        string path = RuntimeRoot + "/SceneTransition.controller";
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(path);
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        SetState(machine, "CrtOff", crtOff);
        SetState(machine, "GlitchWipe", glitch);
        SetState(machine, "ShatterWipe", shatter);
        EditorUtility.SetDirty(controller);
        return controller;
    }

    private static void SetState(AnimatorStateMachine machine, string name, AnimationClip clip)
    {
        AnimatorState state = machine.states.Select(item => item.state).FirstOrDefault(item => item.name == name);
        if (state == null) state = machine.AddState(name);
        state.motion = clip;
        if (name == "GlitchWipe") machine.defaultState = state;
    }

    private static void BuildPrefab(AnimatorController controller)
    {
        GameObject root = new GameObject("SceneTransitionOverlay", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(SceneTransitionPlayer));
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MaxValue;
        root.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;

        GameObject visual = new GameObject("TransitionImage", typeof(RectTransform), typeof(CanvasRenderer),
            typeof(Image), typeof(Animator));
        visual.transform.SetParent(root.transform, false);
        RectTransform rect = visual.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        Image image = visual.GetComponent<Image>();
        image.preserveAspect = false;
        image.raycastTarget = true;
        Animator animator = visual.GetComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.updateMode = AnimatorUpdateMode.UnscaledTime;

        SerializedObject player = new SerializedObject(root.GetComponent<SceneTransitionPlayer>());
        player.FindProperty("transitionImage").objectReferenceValue = image;
        player.FindProperty("transitionAnimator").objectReferenceValue = animator;
        player.ApplyModifiedPropertiesWithoutUndo();

        PrefabUtility.SaveAsPrefabAsset(root, RuntimeRoot + "/SceneTransitionOverlay.prefab");
        UnityEngine.Object.DestroyImmediate(root);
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
