#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class AssemblyPanelAnchorSetup
{
    [MenuItem("Tools/BAS VR/Assembly/Set Up Panel Anchors")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run panel anchor setup in Edit Mode.");

        var catalog = AssetDatabase.LoadAssetAtPath<AssemblyEnvironmentCatalog>(
            "Assets/_GAME/Configs/AssemblyEnvironmentCatalog.asset");
        var core = Open(MenuNavigationService.ConstructorScenePath, out bool closeCore);
        try
        {
            AssemblyPanelAnchor.GetInspectorPanels(core, out var part, out var drone);
            if (part == null || drone == null)
                throw new InvalidOperationException("Inspector panel pair is missing from Assembly Core.");

            var center = AssemblyPanelAnchor.GetPairCenter(part, drone);
            foreach (var entry in catalog.Environments)
            {
                var scene = Open(entry.scenePath, out bool closeScene);
                try
                {
                    if (scene.isDirty)
                        throw new InvalidOperationException("Save the environment scene before setup: " + scene.path);

                    var anchor = scene.GetRootGameObjects()
                        .Select(root => root.GetComponent<AssemblyPanelAnchor>())
                        .SingleOrDefault(item => item != null);
                    if (anchor == null)
                    {
                        var root = new GameObject("AssemblyPanelAnchor");
                        SceneManager.MoveGameObjectToScene(root, scene);
                        root.transform.position = center;
                        anchor = root.AddComponent<AssemblyPanelAnchor>();
                    }

                    anchor.SetPreview(part, drone, center);
                    EditorSceneManager.MarkSceneDirty(scene);
                    if (!EditorSceneManager.SaveScene(scene))
                        throw new InvalidOperationException("Could not save " + scene.path);
                    Debug.Log("Panel anchor ready in " + scene.path);
                }
                finally
                {
                    if (closeScene) EditorSceneManager.CloseScene(scene, true);
                }
            }
        }
        finally
        {
            if (closeCore) EditorSceneManager.CloseScene(core, true);
        }
    }

    private static Scene Open(string path, out bool opened)
    {
        var scene = SceneManager.GetSceneByPath(path);
        opened = !scene.isLoaded;
        return opened ? EditorSceneManager.OpenScene(path, OpenSceneMode.Additive) : scene;
    }
}
#endif
