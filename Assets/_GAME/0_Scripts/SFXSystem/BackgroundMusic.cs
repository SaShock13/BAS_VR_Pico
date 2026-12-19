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
    private AsyncOperationHandle<AudioClip> loaded;
    private int requestVersion;
    private string currentKey;
    private bool loading;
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
        if (primary && !primaryHeld) Next();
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
                if (source != candidate && loaded.IsValid())
                {
                    if (source != null) { source.Stop(); source.clip = null; }
                    Addressables.Release(loaded);
                    loaded = default;
                }
                source = candidate;
                requestVersion++;
                loading = false;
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
        if (label != null) label.text = "Продакшен музыка";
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
        var delay = new WaitForSecondsRealtime(1f);
        while (true)
        {
            yield return delay;
            if (!loading && source != null && source.gameObject.activeInHierarchy && !AudioListener.pause && !source.isPlaying) Next();
        }
    }

    private void Next(bool first = false)
    {
        if (source == null || library == null) return;
        var clips = Development ? library.development : library.production;
        if (clips == null || clips.Length == 0) return;
        var names = Development ? library.developmentNames : library.productionNames;
        int index = first ? -1 : System.Array.IndexOf(clips, currentKey);
        if (!first && index < 0 && source.clip != null) index = System.Array.IndexOf(names, source.clip.name);
        currentKey = clips[(index + 1) % clips.Length];
        loading = true;
        StartCoroutine(LoadTrack(currentKey, ++requestVersion, source));
    }

    private IEnumerator LoadTrack(string key, int version, AudioSource target)
    {
        var handle = Addressables.LoadAssetAsync<AudioClip>(key);
        yield return handle;
        if (version == requestVersion) loading = false;
        if (version != requestVersion || target == null || handle.Status != AsyncOperationStatus.Succeeded)
        {
            Addressables.Release(handle);
            yield break;
        }
        target.Stop();
        target.clip = handle.Result;
        if (loaded.IsValid()) Addressables.Release(loaded);
        loaded = handle;
        target.Play();
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        if (loaded.IsValid()) Addressables.Release(loaded);
        leftPrimary?.Dispose(); rightPrimary?.Dispose(); leftSecondary?.Dispose(); rightSecondary?.Dispose();
        if (instance == this) instance = null;
    }
}
