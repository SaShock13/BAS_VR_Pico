#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class RigidCargoGrabberSetup
{
    public const string Folder = "Assets/_GAME/Prefabs/NewParts/RigidCargoGrabber";
    public const string ConfigPath = "Assets/_GAME/0_Scripts/ASSYMBLY_System/DOMAIN/Parts/NewParts/RigidCargoGrabber/RigidCargoGrabberConfig.asset";
    private const string WinchConfigPath = "Assets/_GAME/0_Scripts/ASSYMBLY_System/DOMAIN/Parts/NewParts/Winch/WinchConfig.asset";
    private const string MenuPath = "Assets/_GAME/Prefabs/UI/AssemblyMenu.prefab";

    [MenuItem("Tools/BAS VR/Setup Rigid Cargo Grabber")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
            throw new InvalidOperationException("Exit Play Mode and Prefab Mode first.");
        var winch = AssetDatabase.LoadAssetAtPath<PartConfig>(WinchConfigPath);
        if (winch == null || winch.Prefab == null) throw new InvalidOperationException("Create the winch prototype first.");
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings == null) throw new InvalidOperationException("Addressables settings missing.");
        Directory.CreateDirectory(Folder);
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
        AssetDatabase.Refresh();
        var config = AssetDatabase.LoadAssetAtPath<PartConfig>(ConfigPath);
        if (config == null)
        {
            config = ScriptableObject.CreateInstance<PartConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
        }
        config.PartId = "newparts/RigidCargoGrabber/RigidCargoGrabber";
        config.PrefabAddress = "Parts/RigidCargoGrabber/RigidCargoGrabber";
        config.PartType = PartType.RigidCargoGrabber;
        config.DisplayName = "Жёсткий захват груза";
        config.Description = "Захват и сброс груза: две Grab-кнопки одновременно.";
        config.AdditionalInfo = "По нажатию ищет груз в пределах 5 см снизу. Жёсткая сцепка без троса; повторное нажатие отпускает груз.";
        config.Mass = .08f;
        config.LocalCenterOfMass = Vector3.zero;
        config.HasConstantMaterial = true;
        var yellow = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/RigidGrabberYellow.mat");
        if (yellow == null)
        {
            yellow = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(yellow, Folder + "/RigidGrabberYellow.mat");
        }
        yellow.SetColor("_BaseColor", new Color(1f, .8f, .02f, 1f));
        yellow.SetFloat("_Smoothness", .2f);
        EditorUtility.SetDirty(yellow);
        var root = PrefabUtility.LoadPrefabContents(AssetDatabase.GetAssetPath(winch.Prefab));
        try
        {
            root.name = "RigidCargoGrabber";
            root.GetComponent<PartViewConfigLink>().Config = config;
            var mount = root.GetComponent<WinchMount>();
            mount.RigidCapture = true;
            mount.RigidReach = .05f;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true)) renderer.sharedMaterial = yellow;
            root.GetComponent<Rigidbody>().mass = config.Mass;
            config.Prefab = PrefabUtility.SaveAsPrefabAsset(root, Folder + "/RigidCargoGrabber.prefab");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(config.Prefab)),
            settings.FindGroup("New Parts") ?? settings.DefaultGroup).SetAddress(config.PrefabAddress);
        winch.Description = "Захват груза тросом. Выпуск и сброс: две Grab-кнопки одновременно.";
        EditorUtility.SetDirty(winch);
        EditorUtility.SetDirty(config);
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        ConfigureSockets();
        NewPartsMigration.RegisterInScenes(new List<PartConfig> { config });
        ArmCoverPrototypeSetup.AddMenuEntry(config);
        PlaceNextToWinch(config, winch);
        AssetDatabase.SaveAssets();
        DroneAttachmentModelSetup.Run();
        Verify();
        Debug.Log("Rigid cargo grabber configured: yellow prefab, 5cm capture, menu neighbour and shared bottom socket.");
    }

    private static void ConfigureSockets()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { NewPartsMigration.Root + "/BottomPlate" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool changed = false;
                foreach (var socket in root.GetComponentsInChildren<SocketView>(true))
                {
                    if (socket.AllowedTypes == null || !socket.AllowedTypes.Contains(PartType.Winch) ||
                        socket.AllowedTypes.Contains(PartType.RigidCargoGrabber)) continue;
                    var data = new SerializedObject(socket);
                    var allowed = data.FindProperty("AllowedTypes");
                    int index = allowed.arraySize++;
                    allowed.GetArrayElementAtIndex(index).intValue = (int)PartType.RigidCargoGrabber;
                    data.ApplyModifiedPropertiesWithoutUndo();
                    changed = true;
                }
                if (changed) PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }

    private static void PlaceNextToWinch(PartConfig config, PartConfig winch)
    {
        var menu = PrefabUtility.LoadPrefabContents(MenuPath);
        try
        {
            var links = menu.GetComponentsInChildren<PartViewConfigLink>(true);
            var winchSlot = links.Single(l => l.Config == winch).gameObject;
            var rigidSlot = links.Single(l => l.Config == config).gameObject;
            var row = winchSlot.transform.parent.GetComponent<ObjectRowManager>();
            var oldRow = rigidSlot.transform.parent.GetComponent<ObjectRowManager>();
            oldRow.allObjects.Remove(rigidSlot);
            rigidSlot.transform.SetParent(row.transform, false);
            row.allObjects.Insert(row.allObjects.IndexOf(winchSlot) + 1, rigidSlot);
            rigidSlot.transform.SetSiblingIndex(winchSlot.transform.GetSiblingIndex() + 1);
            row.RefreshLayout();
            if (oldRow != row) oldRow.RefreshLayout();
            PrefabUtility.SaveAsPrefabAsset(menu, MenuPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(menu); }
    }

    [MenuItem("Tools/BAS VR/Verify Rigid Cargo Grabber")]
    public static void Verify()
    {
        var config = AssetDatabase.LoadAssetAtPath<PartConfig>(ConfigPath);
        if (config == null || config.PartType != PartType.RigidCargoGrabber || config.Prefab == null)
            throw new InvalidOperationException("Rigid grabber config missing.");
        var mount = config.Prefab.GetComponent<WinchMount>();
        if (mount == null || !mount.RigidCapture || mount.RigidCargoAnchor == null || mount.RigidJaws.Length != 3)
            throw new InvalidOperationException("Rigid capture mode/reach incorrect.");
        var material = AssetDatabase.LoadAssetAtPath<Material>(DroneAttachmentModelSetup.ArtPath + "/MAT_FPV_Winch_Atlas.mat");
        if (config.Prefab.GetComponentsInChildren<MeshRenderer>().Any(r => r.sharedMaterial != material))
            throw new InvalidOperationException("Rigid grabber does not use the imported PBR material.");
        var winch = AssetDatabase.LoadAssetAtPath<PartConfig>(WinchConfigPath);
        var menu = AssetDatabase.LoadAssetAtPath<GameObject>(MenuPath);
        var links = menu.GetComponentsInChildren<PartViewConfigLink>(true);
        var rigidSlot = links.Single(l => l.Config == config).gameObject;
        var winchSlot = links.Single(l => l.Config == winch).gameObject;
        var row = winchSlot.transform.parent.GetComponent<ObjectRowManager>();
        if (row.allObjects.IndexOf(rigidSlot) != row.allObjects.IndexOf(winchSlot) + 1)
            throw new InvalidOperationException("Rigid grabber is not next to winch.");
        int sockets = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { NewPartsMigration.Root + "/BottomPlate" }))
        {
            var plate = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (!plate.GetComponentsInChildren<SocketView>(true).Any(s => s.AllowedTypes != null &&
                s.AllowedTypes.Contains(PartType.Winch) && s.AllowedTypes.Contains(PartType.RigidCargoGrabber)))
                throw new InvalidOperationException("Missing shared bottom mount on " + plate.name);
            sockets++;
        }
        var address = AddressableAssetSettingsDefaultObject.Settings.FindAssetEntry(
            AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(config.Prefab)))?.address;
        if (address != config.PrefabAddress) throw new InvalidOperationException("Addressables registration missing.");
        Debug.Log($"Rigid grabber verification passed: articulated FBX, neighbouring menu entry, capture point, {sockets} bottom mounts.");
    }
}
#endif
