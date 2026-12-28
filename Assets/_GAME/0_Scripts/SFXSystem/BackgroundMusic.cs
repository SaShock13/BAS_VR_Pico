using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

public sealed class BackgroundMusic : MonoBehaviour
{
    private const string Preference = "BackgroundMusic.Development";
    private static BackgroundMusic instance;
    private MusicLibrary library;
    private AudioSource source;
    private InputAction leftPrimary, rightPrimary, leftSecondary, rightSecondary;
    private Coroutine playback;
    // Keep only the playing track and one prepared/requested track, never the playlist.
    private sealed class Track
    {
        public readonly string Key;
        public AsyncOperationHandle<AudioClip> Handle;
        public Track(string key)
        {
            Key = key;
            Handle = Addressables.LoadAssetAsync<AudioClip>(key);
            Handle.Completed += OnLoaded;
        }
        private void OnLoaded(AsyncOperationHandle<AudioClip> handle)
        {
            // Some providers return the clip before its streaming buffer is prepared.
            if (Handle.IsValid() && handle.Status == AsyncOperationStatus.Succeeded)
                PrepareAudioData(handle.Result);
        }
        public AudioClip Clip => Handle.IsValid() && Handle.IsDone && Handle.Status == AsyncOperationStatus.Succeeded
            ? Handle.Result : null;
        public void Release()
        {
            if (Handle.IsValid()) Addressables.Release(Handle);
            Handle = default;
        }
    }
    private Track loaded, pending, prepared;

    private static void PrepareAudioData(AudioClip clip)
    {
        // Never introduce a synchronous fallback for old, incorrectly imported bundles.
        if (clip != null && clip.loadInBackground && clip.loadState == AudioDataLoadState.Unloaded)
            clip.LoadAudioData();
    }
    private int requestVersion;
    private string currentKey;
    private bool loading;
    private float retryAfter;
    private bool primaryHeld, secondaryHeld;
    private readonly List<Toggle> toggles = new List<Toggle>();
    private bool Development { get => PlayerPrefs.GetInt(Preference, 0) != 0; set { PlayerPrefs.SetInt(Preference, value ? 1 : 0); PlayerPrefs.Save(); } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (instance != null) return;
        var host = new GameObject("Background music controller");
        DontDestroyOnLoad(host);
        instance = host.AddComponent<BackgroundMusic>();
    }

    private void Awake()
    {
        library = Resources.Load<MusicLibrary>("BackgroundMusicLibrary");
        leftPrimary = Action("left primary", "<XRController>{LeftHand}/primaryButton");
        rightPrimary = Action("right primary", "<XRController>{RightHand}/primaryButton");
        leftSecondary = Action("left secondary", "<XRController>{LeftHand}/secondaryButton");
        rightSecondary = Action("right secondary", "<XRController>{RightHand}/secondaryButton");
        SceneManager.sceneLoaded += SceneLoaded;
        for (int i = 0; i < SceneManager.sceneCount; i++) SetupScene(SceneManager.GetSceneAt(i));
    }

    private InputAction Action(string name, string binding)
    {
        var action = new InputAction(name, InputActionType.Button, binding);
        action.performed += OnButton;
        action.canceled += OnButton;
        action.Enable();
        return action;
    }

    private void OnButton(InputAction.CallbackContext context)
    {
        bool primary = leftPrimary.IsPressed() && rightPrimary.IsPressed();
        bool secondary = leftSecondary.IsPressed() && rightSecondary.IsPressed();
        if (primary && !primaryHeld) Next(random: true);
        if (secondary && !secondaryHeld) SetProduction(Development);
        primaryHeld = primary;
        secondaryHeld = secondary;
    }

    private void SceneLoaded(Scene scene, LoadSceneMode mode) => SetupScene(scene);
    private void SetupScene(Scene scene)
    {
        if (!scene.isLoaded) return;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var settings in root.GetComponentsInChildren<RenderDistanceSettingsView>(true))
                AddSettingsToggle(settings.transform);
            foreach (var candidate in root.GetComponentsInChildren<AudioSource>(true))
            {
                string n = candidate.gameObject.name.Replace(" ", "").ToLowerInvariant();
                if (n != "backgroundmusic" && n != "musicbackground") continue;
                if (source == candidate) continue;
                if (source != null && loaded != null)
                {
                    source.Stop(); source.clip = null;
                }
                requestVersion++;
                loaded?.Release(); loaded = null;
                pending?.Release(); pending = null;
                prepared?.Release(); prepared = null;
                source = candidate;
                loading = false;
                retryAfter = 0;
                currentKey = null;
                source.loop = false;
                if (playback != null) StopCoroutine(playback);
                playback = StartCoroutine(WaitForTrack());
            }
        }
    }

    private void AddSettingsToggle(Transform settings)
    {
        if (settings.Find("MusicLibraryToggle") != null) return;
        var fog = settings.Find("Fog");
        if (fog == null) return;
        var row = Instantiate(fog.gameObject, settings);
        row.name = "MusicLibraryToggle";
        var rect = (RectTransform)row.transform;
        rect.anchoredPosition += new Vector2(0, -75);
        var hint = settings.Find("Hint");
        if (hint != null) hint.gameObject.SetActive(false);
        var toggle = row.GetComponent<Toggle>();
        toggle.onValueChanged = new Toggle.ToggleEvent();
        toggle.SetIsOnWithoutNotify(!Development);
        toggles.Add(toggle);
        var label = row.GetComponentInChildren<TMP_Text>(true);
        if (label != null) LocalizedGameText.Set(label, "Продакшен музыка");
        toggle.onValueChanged.AddListener(SetProduction);
    }

    private void SetProduction(bool production)
    {
        Development = !production;
        for (int i = toggles.Count - 1; i >= 0; i--)
        {
            if (toggles[i] == null) toggles.RemoveAt(i);
            else toggles[i].SetIsOnWithoutNotify(production);
        }
        Next(true);
    }

    private IEnumerator WaitForTrack()
    {
        var delay = new WaitForSecondsRealtime(.1f);
        while (true)
        {
            yield return delay;
            if (loading || source == null || !source.isActiveAndEnabled || !source.gameObject.activeInHierarchy ||
                AudioListener.pause || Time.unscaledTime < retryAfter) continue;
            if (!source.isPlaying) Next();
            else if (prepared == null) PrepareNext();
        }
    }

    private int CurrentIndex(string[] clips, string[] names, bool playingOnly = false)
    {
        string key = playingOnly ? loaded?.Key : currentKey;
        int index = System.Array.IndexOf(clips, key);
        if (index < 0 && source != null && source.clip != null && names != null)
            index = System.Array.IndexOf(names, source.clip.name);
        return index;
    }

    internal static int SelectTrackIndex(int count, int current, bool random)
    {
        if (count <= 0) return -1;
        if (!random) return (current + 1) % count;
        if (count == 1) return 0;
        if (current < 0 || current >= count) return Random.Range(0, count);
        int selected = Random.Range(0, count - 1);
        return selected >= current ? selected + 1 : selected;
    }

    private void PrepareNext()
    {
        if (library == null) return;
        var clips = Development ? library.development : library.production;
        if (clips == null || clips.Length == 0) return;
        var names = Development ? library.developmentNames : library.productionNames;
        string key = clips[SelectTrackIndex(clips.Length, CurrentIndex(clips, names), false)];
        // A single-track list can reuse the playing handle.
        if (loaded != null && loaded.Key == key) return;
        prepared = new Track(key);
    }

    private void Next(bool first = false, bool random = false)
    {
        if (source == null || library == null) return;
        var clips = Development ? library.development : library.production;
        if (clips == null || clips.Length == 0) return;
        var names = Development ? library.developmentNames : library.productionNames;
        int index = first ? -1 : CurrentIndex(clips, names, random);
        currentKey = clips[SelectTrackIndex(clips.Length, index, random)];
        ++requestVersion;
        pending?.Release(); pending = null;
        if (loaded != null && loaded.Key == currentKey)
        {
            prepared?.Release(); prepared = null;
            loading = false;
            source.Stop(); source.Play();
            return;
        }
        if (prepared != null && prepared.Key == currentKey)
        {
            pending = prepared;
            prepared = null;
        }
        else
        {
            prepared?.Release(); prepared = null;
            pending = new Track(currentKey);
        }
        loading = true;
        StartCoroutine(LoadTrack(pending, requestVersion, source));
    }

    private IEnumerator LoadTrack(Track track, int version, AudioSource target)
    {
        // A released pending request must not be queried through an invalid handle.
        while (version == requestVersion && track.Handle.IsValid() && !track.Handle.IsDone)
            yield return null;
        var clip = track.Clip;
        PrepareAudioData(clip);
        // Import settings preload only the streaming buffer, asynchronously.
        while (version == requestVersion && clip != null && clip.loadState == AudioDataLoadState.Loading)
            yield return null;
        if (version != requestVersion || target == null)
        {
            track.Release();
            yield break;
        }
        pending = null;
        loading = false;
        if (clip == null || clip.loadState != AudioDataLoadState.Loaded)
        {
            track.Release();
            retryAfter = Time.unscaledTime + 5f;
            Debug.LogWarning("Background music could not load: " + track.Key);
            yield break;
        }
        target.Stop();
        target.clip = clip;
        loaded?.Release();
        loaded = track;
        target.Play();
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        ++requestVersion;
        if (source != null && loaded != null) { source.Stop(); source.clip = null; }
        loaded?.Release();
        pending?.Release();
        prepared?.Release();
        leftPrimary?.Dispose(); rightPrimary?.Dispose(); leftSecondary?.Dispose(); rightSecondary?.Dispose();
        if (instance == this) instance = null;
    }
}
