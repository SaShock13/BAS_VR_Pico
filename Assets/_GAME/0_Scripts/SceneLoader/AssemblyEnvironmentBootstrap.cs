using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

// Lives in AssemblyCoreScene. Each environment supplies the XR rig's starting pose.
public sealed class AssemblyEnvironmentBootstrap : MonoBehaviour
{
    [SerializeField] private AssemblyEnvironmentCatalog catalog;
    [SerializeField] private Transform playerRoot;

    private TaskCompletionSource<bool> _preparation;
    public bool IsReady { get; private set; }

    private void Awake()
    {
        if (isActiveAndEnabled)
            _preparation = LoadingSceneTransition.RegisterPreparation(gameObject.scene);
    }

    private void OnDestroy() => _preparation?.TrySetResult(false);

    private async void Start()
    {
        try
        {
            if (catalog == null || playerRoot == null)
                throw new InvalidOperationException("Assembly environment catalog or player root is missing.");
            var entry = catalog.Find(AssemblyEnvironmentSession.EnvironmentId);
            if (entry == null && catalog.Environments.Count > 0) entry = catalog.Environments[0];
            if (entry == null || string.IsNullOrWhiteSpace(entry.id)
                || string.IsNullOrWhiteSpace(entry.scenePath) || entry.scenePath == gameObject.scene.path
                || !Application.CanStreamedLevelBeLoaded(entry.scenePath))
                throw new InvalidOperationException("Assembly environment is missing or not included in Build Profiles.");

            var scene = SceneManager.GetSceneByPath(entry.scenePath);
            if (!scene.isLoaded)
            {
                var operation = SceneManager.LoadSceneAsync(entry.scenePath, LoadSceneMode.Additive);
                if (operation == null) throw new InvalidOperationException("Cannot load " + entry.scenePath);
                while (!operation.isDone)
                {
                    LoadingSceneTransition.ReportPreparation(_preparation, operation.progress / 0.9f);
                    await Awaitable.NextFrameAsync();
                }
                scene = SceneManager.GetSceneByPath(entry.scenePath);
                if (this == null)
                {
                    if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
                    return;
                }
            }
            LoadingSceneTransition.ReportPreparation(_preparation, 1f);
            if (!scene.IsValid() || !scene.isLoaded || !SceneManager.SetActiveScene(scene))
                throw new InvalidOperationException("Cannot activate assembly environment: " + entry.scenePath);
            var spawn = GetPlayerSpawn(scene);
            var entryPose = FindEntryPose(playerRoot);
            if (entryPose != null && entryPose.isActiveAndEnabled)
                entryPose.SetSpawn(spawn);
            else
                playerRoot.SetPositionAndRotation(spawn.position, spawn.rotation);
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.TryGetComponent<AssemblyPanelAnchor>(out var anchor)) continue;
                anchor.PlacePanels(gameObject.scene);
                break;
            }
            AssemblyEnvironmentSession.EnvironmentId = entry.id;
            if (LightmapSettings.lightProbes != null && LightmapSettings.lightProbes.count > 0)
                LightProbes.Tetrahedralize();
            IsReady = true;
            _preparation?.TrySetResult(true);
        }
        catch (Exception exception)
        {
            if (this == null) return;
            Debug.LogException(exception, this);
            _preparation?.TrySetResult(false);
            // Do not strand the user in a Core scene without a floor or environment.
            if (Application.CanStreamedLevelBeLoaded("BootMenu"))
                SceneManager.LoadSceneAsync("BootMenu", LoadSceneMode.Single);
        }
    }

    internal static XRSceneEntryPose FindEntryPose(Transform root) =>
        root.GetComponentInChildren<XRSceneEntryPose>();

    internal static Transform GetPlayerSpawn(Scene scene)
    {
        Transform spawn = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name != "PlayerSpawn") continue;
            if (spawn != null) throw new InvalidOperationException("Multiple PlayerSpawn objects in " + scene.path);
            spawn = root.transform;
        }
        return spawn != null ? spawn : throw new InvalidOperationException("PlayerSpawn is missing in " + scene.path);
    }
}
