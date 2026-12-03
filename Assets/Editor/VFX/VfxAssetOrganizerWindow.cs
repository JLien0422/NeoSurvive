using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public sealed class VfxAssetOrganizerWindow : EditorWindow
{
    private const string ArtRoot = "Assets/Art/VFX/Sources";
    private const string PrefabRoot = "Assets/Prefabs/VFX";

    private enum CharacterGroup { Shared, Hacker, Cyborg, Enemy, UI }
    private enum EffectUsage { Cast, Projectile, Hit, Area, Loop, Death, UI }

    [SerializeField] private List<Object> assets = new List<Object>();
    [SerializeField] private string source = "PVFX";
    [SerializeField] private CharacterGroup character = CharacterGroup.Shared;
    [SerializeField] private string weapon = "Common";
    [SerializeField] private EffectUsage usage = EffectUsage.Hit;
    private Vector2 scroll;

    [MenuItem("Tools/NeoSurvive/VFX Asset Organizer")]
    private static void Open()
    {
        GetWindow<VfxAssetOrganizerWindow>("VFX Organizer").minSize = new Vector2(460f, 420f);
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("VFX Asset Organizer", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Project 창의 이펙트 파일을 아래 영역에 드래그하세요. 원본은 유지하고 정해진 폴더로 복사합니다.",
            MessageType.Info);

        source = EditorGUILayout.TextField("Source", source);
        character = (CharacterGroup)EditorGUILayout.EnumPopup("Character", character);
        weapon = EditorGUILayout.TextField("Weapon / Skill", weapon);
        usage = (EffectUsage)EditorGUILayout.EnumPopup("Usage", usage);

        string artFolder = BuildFolder(ArtRoot);
        string prefabFolder = BuildFolder(PrefabRoot);
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Art destination", artFolder, EditorStyles.miniLabel);
        EditorGUILayout.LabelField("Prefab destination", prefabFolder, EditorStyles.miniLabel);

        DrawDropArea();
        DrawAssetList();

        using (new EditorGUI.DisabledScope(assets.Count == 0 || !IsInputValid()))
        {
            if (GUILayout.Button("Copy To Organized Folders", GUILayout.Height(32f)))
                CopyAssets();
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Open Art Folder")) OpenFolder(artFolder);
            if (GUILayout.Button("Open Prefab Folder")) OpenFolder(prefabFolder);
            if (GUILayout.Button("Clear List")) assets.Clear();
        }
    }

    private void DrawDropArea()
    {
        Rect rect = GUILayoutUtility.GetRect(0f, 72f, GUILayout.ExpandWidth(true));
        GUI.Box(rect, "Drop VFX assets here", EditorStyles.helpBox);

        Event current = Event.current;
        if (!rect.Contains(current.mousePosition) ||
            (current.type != EventType.DragUpdated && current.type != EventType.DragPerform))
            return;

        DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
        if (current.type == EventType.DragPerform)
        {
            DragAndDrop.AcceptDrag();
            foreach (Object item in DragAndDrop.objectReferences)
            {
                string path = AssetDatabase.GetAssetPath(item);
                if (!string.IsNullOrEmpty(path) && !AssetDatabase.IsValidFolder(path) && !assets.Contains(item))
                    assets.Add(item);
            }
        }
        current.Use();
    }

    private void DrawAssetList()
    {
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField($"Queued Assets ({assets.Count})", EditorStyles.boldLabel);
        scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.MinHeight(130f));
        for (int i = assets.Count - 1; i >= 0; i--)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                assets[i] = EditorGUILayout.ObjectField(assets[i], typeof(Object), false);
                if (GUILayout.Button("Ping", GUILayout.Width(42f)) && assets[i] != null)
                    EditorGUIUtility.PingObject(assets[i]);
                if (GUILayout.Button("X", GUILayout.Width(24f)))
                    assets.RemoveAt(i);
            }
        }
        EditorGUILayout.EndScrollView();
    }

    private void CopyAssets()
    {
        string artFolder = BuildFolder(ArtRoot);
        string prefabFolder = BuildFolder(PrefabRoot);
        EnsureFolder(artFolder);
        EnsureFolder(prefabFolder);

        int copied = 0;
        foreach (Object asset in assets)
        {
            if (asset == null) continue;

            string sourcePath = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(sourcePath)) continue;

            string destinationFolder = asset is GameObject ? prefabFolder : artFolder;
            string destinationPath = AssetDatabase.GenerateUniqueAssetPath(
                destinationFolder + "/" + Path.GetFileName(sourcePath));

            if (AssetDatabase.CopyAsset(sourcePath, destinationPath))
                copied++;
            else
                Debug.LogError($"[VFX Organizer] Copy failed: {sourcePath}");
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[VFX Organizer] Copied {copied}/{assets.Count} assets. Original assets were not moved.");
    }

    private string BuildFolder(string root)
    {
        return $"{root}/{Sanitize(source)}/{character}/{Sanitize(weapon)}/{usage}";
    }

    private bool IsInputValid()
    {
        return !string.IsNullOrWhiteSpace(Sanitize(source)) &&
               !string.IsNullOrWhiteSpace(Sanitize(weapon));
    }

    private static string Sanitize(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        foreach (char invalid in Path.GetInvalidFileNameChars())
            value = value.Replace(invalid.ToString(), string.Empty);
        return value.Trim().Replace("/", string.Empty).Replace("\\", string.Empty);
    }

    private static void EnsureFolder(string path)
    {
        string current = "Assets";
        string[] parts = path.Split('/');
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    private static void OpenFolder(string path)
    {
        EnsureFolder(path);
        Object folder = AssetDatabase.LoadAssetAtPath<Object>(path);
        Selection.activeObject = folder;
        EditorGUIUtility.PingObject(folder);
    }
}
