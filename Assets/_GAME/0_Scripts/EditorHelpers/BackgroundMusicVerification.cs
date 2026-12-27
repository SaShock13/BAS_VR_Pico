#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public static class BackgroundMusicVerification
{
    [MenuItem("Tools/BAS VR/Verify Background Music")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Verify music outside Play Mode.");
        var library = Resources.Load<MusicLibrary>("BackgroundMusicLibrary");
        Require(library != null, "Missing background music library.");
        VerifySelection(library.production.Length);
        VerifySelection(library.development.Length);
        VerifySelection(0);
        VerifySelection(1);
        VerifySelection(2);
        int checkedClips = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[]
                 { "Assets/_GAME/Audio/Music", "Assets/_GAME/Audio/OnlyDevelopment_Music" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            Require(importer.loadInBackground, "Main-thread audio loading: " + path);
            VerifySettings(importer.defaultSampleSettings, path);
            foreach (string platform in new[] { "Android", "Standalone" })
                if (importer.ContainsSampleSettingsOverride(platform))
                    VerifySettings(importer.GetOverrideSampleSettings(platform), path + " (" + platform + ")");
            checkedClips++;
        }
        Require(checkedClips > 0, "No music imports checked.");
        Debug.Log("PASS: random selection excludes current track; sequential order/wrap; empty/single/two-track lists; " +
            checkedClips + " music imports use background streaming with buffer preload.");
    }

    private static void VerifySelection(int count)
    {
        var savedRandomState = UnityEngine.Random.state;
        try
        {
            UnityEngine.Random.InitState(271828);
            if (count == 0)
            {
                Require(BackgroundMusic.SelectTrackIndex(0, -1, false) == -1 &&
                    BackgroundMusic.SelectTrackIndex(0, -1, true) == -1, "Empty playlist selection.");
                return;
            }
            Require(BackgroundMusic.SelectTrackIndex(count, -1, false) == 0, "Playlist must start at first track.");
            for (int current = -1; current < count; current++)
            {
                Require(BackgroundMusic.SelectTrackIndex(count, current, false) == (current + 1) % count,
                    "Automatic order changed.");
                bool varied = false;
                int previous = -1;
                for (int sample = 0; sample < 128; sample++)
                {
                    int selected = BackgroundMusic.SelectTrackIndex(count, current, true);
                    Require(selected >= 0 && selected < count, "Track selected outside current playlist.");
                    Require(count == 1 || selected != current, "Random repeated current track.");
                    varied |= previous >= 0 && selected != previous;
                    previous = selected;
                }
                Require(count <= 2 || varied, "Random selection always returned the same track.");
            }
        }
        finally { UnityEngine.Random.state = savedRandomState; }
    }

    private static void VerifySettings(AudioImporterSampleSettings samples, string path)
    {
        Require(samples.loadType == AudioClipLoadType.Streaming, "Whole-track decompression: " + path);
        Require(samples.preloadAudioData, "Streaming buffer is not preloaded: " + path);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
#endif
