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
    private static readonly string[] MusicFolders =
        { "Assets/_GAME/Audio/Music", "Assets/_GAME/Audio/OnlyDevelopment_Music" };

    [MenuItem("Tools/BAS VR/Configure Music Streaming")]
    public static void ConfigureStreaming()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Configure music import outside Play Mode.");
        int changed = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", MusicFolders))
            if (ConfigureStreaming(AssetDatabase.GUIDToAssetPath(guid))) changed++;
        Debug.Log("Music streaming configured; updated clips: " + changed);
    }

    private static bool ConfigureStreaming(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as AudioImporter;
        if (importer == null) throw new InvalidOperationException("Missing music importer: " + path);
        bool changed = false;
        var samples = importer.defaultSampleSettings;
        if (samples.loadType != AudioClipLoadType.Streaming || !samples.preloadAudioData)
        {
            samples.loadType = AudioClipLoadType.Streaming;
            samples.preloadAudioData = true;
            importer.defaultSampleSettings = samples;
            changed = true;
        }
        // Existing platform overrides must not restore synchronous full-song decoding.
        foreach (string platform in new[] { "Android", "Standalone" })
        {
            if (!importer.ContainsSampleSettingsOverride(platform)) continue;
            samples = importer.GetOverrideSampleSettings(platform);
            if (samples.loadType == AudioClipLoadType.Streaming && samples.preloadAudioData) continue;
            samples.loadType = AudioClipLoadType.Streaming;
            samples.preloadAudioData = true;
            importer.SetOverrideSampleSettings(platform, samples);
            changed = true;
        }
        if (!importer.loadInBackground) { importer.loadInBackground = true; changed = true; }
        if (changed) importer.SaveAndReimport();
        return changed;
    }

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
            ConfigureStreaming(paths[i]);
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
