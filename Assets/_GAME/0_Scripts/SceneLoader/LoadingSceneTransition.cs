using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class LoadingSceneTransition
{
    public const string ScenePath = "Assets/Scenes/LoadingScene.unity";

    private const string LoadingLayerName = "LoadingScreen";
    private const float CoreWeight = 0.65f;
    private const float EnvironmentWeight = 0.30f;
    private static LoadingSceneTransition _active;

    private string _destination;
    private LoadingScreenView _view;
    private TaskCompletionSource<bool> _preparation;
    private Camera _destinationCamera;
    private int _destinationCullingMask;
    private CameraClearFlags _destinationClearFlags;
    private Color _destinationBackground;

    public async Task LoadAsync(string scenePath)
    {
        if (_active != null)
            throw new InvalidOperationException("A scene transition is already running.");
        var destinationIndex = SceneUtility.GetBuildIndexByScenePath(scenePath);
        if (scenePath == ScenePath || destinationIndex < 0)
            throw new ArgumentException("Destination scene is unavailable: " + scenePath, nameof(scenePath));
        var loadingIndex = SceneUtility.GetBuildIndexByScenePath(ScenePath);
        if (loadingIndex < 0)
            throw new InvalidOperationException("LoadingScene is missing from Build Profiles.");
        var loadingLayer = LayerMask.NameToLayer(LoadingLayerName);
        if (loadingLayer < 0)
            throw new InvalidOperationException("The LoadingScreen layer is missing.");
        var sourceCamera = Camera.main;
        if (sourceCamera == null)
            throw new InvalidOperationException("A main camera is required for the loading scene.");

        var sourceTransform = sourceCamera.transform;
        var sourceScene = sourceCamera.gameObject.scene;
        var sourceBuildIndex = sourceScene.buildIndex;
        var sourceParent = sourceTransform.parent;
        var sourceSibling = sourceTransform.GetSiblingIndex();
        var sourcePosition = sourceTransform.localPosition;
        var sourceRotation = sourceTransform.localRotation;
        var sourceScale = sourceTransform.localScale;
        var sourceMask = sourceCamera.cullingMask;
        var sourceClearFlags = sourceCamera.clearFlags;
        var sourceBackground = sourceCamera.backgroundColor;
        _active = this;
        _destination = scenePath;
        try
        {
            sourceCamera.cullingMask = 1 << loadingLayer;
            sourceCamera.clearFlags = CameraClearFlags.SolidColor;
            sourceCamera.backgroundColor = Color.black;
            // Keep the existing XR camera through the first Single load only.
            sourceTransform.SetParent(null, true);
            UnityEngine.Object.DontDestroyOnLoad(sourceCamera.gameObject);

            await WaitForLoad(StartLoad(loadingIndex, LoadSceneMode.Single));
            var loadingScene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.MoveGameObjectToScene(sourceCamera.gameObject, loadingScene);
            foreach (var root in loadingScene.GetRootGameObjects())
            {
                if (root.TryGetComponent(out _view)) break;
            }
            if (_view == null || !_view.IsConfigured)
                throw new InvalidOperationException("LoadingScene has no configured LoadingScreenView.");

            UnityEngine.Object.DontDestroyOnLoad(_view.gameObject);
            _view.Follow(sourceCamera);
            _view.ShowProgress(0f);
            SceneManager.sceneLoaded += OnSceneLoaded;
            await Awaitable.NextFrameAsync();

            var operation = StartLoad(destinationIndex, LoadSceneMode.Single);
            while (!operation.isDone)
            {
                _view.ShowProgress(CoreWeight * Mathf.Clamp01(operation.progress / 0.9f));
                await Awaitable.NextFrameAsync();
            }

            if (_preparation != null && !await _preparation.Task) return;
            _view.ShowProgress(1f);
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();
        }
        catch
        {
            if (sourceCamera != null && sourceScene.isLoaded)
            {
                SceneManager.MoveGameObjectToScene(sourceCamera.gameObject, sourceScene);
                sourceTransform.SetParent(sourceParent, false);
                sourceTransform.SetSiblingIndex(sourceSibling);
                sourceTransform.SetLocalPositionAndRotation(sourcePosition, sourceRotation);
                sourceTransform.localScale = sourceScale;
                sourceCamera.cullingMask = sourceMask;
                sourceCamera.clearFlags = sourceClearFlags;
                sourceCamera.backgroundColor = sourceBackground;
            }
            else if (SceneManager.GetSceneByPath(ScenePath).isLoaded && sourceBuildIndex >= 0)
            {
                await WaitForLoad(StartLoad(sourceBuildIndex, LoadSceneMode.Single));
            }
            throw;
        }
        finally
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            RestoreDestinationCamera();
            if (_view != null) UnityEngine.Object.Destroy(_view.gameObject);
            _view = null;
            _preparation = null;
            _destination = null;
            _active = null;
        }
    }

    internal static TaskCompletionSource<bool> RegisterPreparation(Scene scene)
    {
        if (_active == null || scene.path != _active._destination) return null;
        return _active._preparation ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    internal static void ReportPreparation(TaskCompletionSource<bool> preparation, float progress)
    {
        if (preparation == null || _active?._preparation != preparation) return;
        _active._view.ShowProgress(CoreWeight + EnvironmentWeight * Mathf.Clamp01(progress));
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single || scene.path != _destination || _view == null) return;
        var camera = Camera.main;
        _view.Follow(camera);
        if (camera == null) return;

        _destinationCamera = camera;
        _destinationCullingMask = camera.cullingMask;
        _destinationClearFlags = camera.clearFlags;
        _destinationBackground = camera.backgroundColor;
        // Keep the environment hidden while the destination scene prepares it.
        camera.cullingMask = 1 << _view.gameObject.layer;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
    }

    private void RestoreDestinationCamera()
    {
        if (_destinationCamera != null)
        {
            _destinationCamera.cullingMask = _destinationCullingMask;
            _destinationCamera.clearFlags = _destinationClearFlags;
            _destinationCamera.backgroundColor = _destinationBackground;
        }
        _destinationCamera = null;
    }

    private static AsyncOperation StartLoad(int buildIndex, LoadSceneMode mode)
    {
        return SceneManager.LoadSceneAsync(buildIndex, mode)
            ?? throw new InvalidOperationException("Could not load scene at build index " + buildIndex);
    }

    private static async Awaitable WaitForLoad(AsyncOperation operation)
    {
        while (!operation.isDone) await Awaitable.NextFrameAsync();
    }
}
