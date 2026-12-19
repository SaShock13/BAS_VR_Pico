#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.AddressableAssets;

public static class BackgroundMusicLibraryBuilder
{
    [MenuItem("Tools/BAS VR/Rebuild Music Library")]
    public static void Rebuild()
    {
        const string folder = "Assets/_GAME/Resources";
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/_GAME", "Resources");
        const string path = folder + "/BackgroundMusicLibrary.asset";
        var library = AssetDatabase.LoadAssetAtPath<MusicLibrary>(path);
        if (library == null)
        {
            library = ScriptableObject.CreateInstance<MusicLibrary>();
            AssetDatabase.CreateAsset(library, path);
        }
        Fill("Assets/_GAME/Audio/Music", out library.production, out library.productionNames);
        Fill("Assets/_GAME/Audio/OnlyDevelopment_Music", out library.development, out library.developmentNames);
        EditorUtility.SetDirty(library);
        AssetDatabase.SaveAssets();
    }

    private static void Fill(string folder, out string[] keys, out string[] names)
    {
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings == null) throw new InvalidOperationException("Addressables settings are missing.");
        var paths = AssetDatabase.FindAssets("t:AudioClip", new[] { folder })
            .Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
        keys = new string[paths.Length];
        names = new string[paths.Length];
        for (int i = 0; i < paths.Length; i++)
        {
            string guid = AssetDatabase.AssetPathToGUID(paths[i]);
            var entry = settings.FindAssetEntry(guid) ?? settings.CreateOrMoveEntry(guid, settings.DefaultGroup);
            keys[i] = entry.address;
            names[i] = System.IO.Path.GetFileNameWithoutExtension(paths[i]);
        }
        EditorUtility.SetDirty(settings);
    }
}

public sealed class MusicLibraryBuildProcessor : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;
    public void OnPreprocessBuild(BuildReport report) => BackgroundMusicLibraryBuilder.Rebuild();
}
#endif
