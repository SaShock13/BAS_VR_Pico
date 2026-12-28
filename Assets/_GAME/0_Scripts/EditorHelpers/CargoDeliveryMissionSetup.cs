#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CargoDeliveryMissionSetup
{
    public const string ScenePath = "Assets/Scenes/FlightScenes/FlightScene_CargoDelivery.unity";
    private const string MissionPath = "Assets/_GAME/0_Scripts/MissionsSystem/Definitions/CargoMission.asset";

    [MenuItem("Tools/BAS VR/Flight/Setup Cargo Delivery Mission")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null &&
            !AssetDatabase.CopyAsset(FlightEnvironmentSetup.EnvironmentPath, ScenePath))
            throw new InvalidOperationException("Could not create delivery scene.");
        var scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            if (scene.isDirty) throw new InvalidOperationException("Save delivery scene first.");
            var context = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<FlightEnvironmentContext>(true)).Single();
            var old = context.transform.Find("Cargo Delivery Course");
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var root = new GameObject("Cargo Delivery Course");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.SetParent(context.transform, true);
            var wall = Material("CargoCourseWall", new Color(.13f, .29f, .36f));
            var pad = Material("CargoDeliveryPad", new Color(.12f, .65f, .3f));
            var damaged = Material("CargoBroken", new Color(.85f, .22f, .08f));
            Box(root.transform, wall, "Left boundary", new Vector3(-3.2f, 1.75f, 16.5f), new Vector3(.3f, 3.5f, 15));
            Box(root.transform, wall, "Right boundary", new Vector3(3.2f, 1.75f, 16.5f), new Vector3(.3f, 3.5f, 15));
            var points = context.missionPoints.Where(p => p != null && p.Id != MissionPointId.Checkpoint01 &&
                p.Id != MissionPointId.Checkpoint02 && p.Id != MissionPointId.Checkpoint03).ToList();
            for (int i = 0; i < 3; i++)
            {
                float z = 12f + i * 4f;
                float direction = i == 1 ? -1f : 1f;
                Box(root.transform, wall, "Baffle " + (i + 1), new Vector3(-direction, 1.75f, z), new Vector3(4.2f, 3.5f, .3f));
                var marker = new GameObject("Проход " + (i + 1));
                marker.transform.SetParent(root.transform, false);
                marker.transform.position = new Vector3(direction * 2.1f, 1.8f, z);
                var point = marker.AddComponent<MissionPoint>();
                point.Id = (MissionPointId)((int)MissionPointId.Checkpoint01 + i);
                points.Add(point);
                Box(root.transform, pad, "Passage marking " + (i + 1), new Vector3(direction * 2.1f, .025f, z), new Vector3(1.7f, .03f, 1.3f));
            }
            Box(root.transform, pad, "Delivery platform", new Vector3(0, .25f, 23), new Vector3(1.5f, .5f, 1.5f));
            var delivery = points.Single(p => p.Id == MissionPointId.Delivery);
            delivery.transform.position = new Vector3(0, .5f, 23);
            context.missionPoints = points.ToArray();
            var cargo = context.cargo;
            if (cargo == null) throw new InvalidOperationException("Cargo missing.");
            var previousBroken = cargo.transform.Find("Broken Cargo");
            if (previousBroken != null) UnityEngine.Object.DestroyImmediate(previousBroken.gameObject);
            var broken = new GameObject("Broken Cargo");
            broken.transform.SetParent(cargo.transform, false);
            for (int i = 0; i < 5; i++)
            {
                var shard = Box(broken.transform, damaged, "Broken piece " + i, Vector3.zero, Vector3.one);
                shard.transform.localPosition = new Vector3((i % 3 - 1) * .32f, (i / 3) * .25f - .25f, (i % 2 - .5f) * .5f);
                shard.transform.localScale = new Vector3(.45f, .3f, .45f);
                shard.transform.localRotation = Quaternion.Euler(i * 19, i * 37, i * 23);
                shard.isStatic = false;
                UnityEngine.Object.DestroyImmediate(shard.GetComponent<Collider>());
            }
            broken.SetActive(false);
            var cargoData = new SerializedObject(cargo);
            cargoData.FindProperty("breakingImpulse").floatValue = .55f;
            cargoData.FindProperty("brokenVisual").objectReferenceValue = broken;
            cargoData.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(context);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Scene save failed.");
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        ConfigureMission();
        AssetDatabase.SaveAssets();
        Debug.Log("Cargo delivery configured: instructions, pickup, three loaded passages, gentle release; dedicated scene.");
    }

    private static void ConfigureMission()
    {
        var mission = AssetDatabase.LoadAssetAtPath<MissionDefinition>(MissionPath);
        mission.Briefing = "Доставьте хрупкий груз через три прохода лабиринта на зелёную площадку. Сильный удар разрушит груз и провалит миссию.";
        mission.BriefingNotificationDuration = 6f;
        mission.Steps.Clear();
        var instructions = Step<CargoHandlingStepData>(mission, "Cargo handling");
        instructions.Instructions = "Управление грузом: прочитайте три подсказки — лебёдка, жёсткий захват и аккуратный сброс. Затем подберите груз.";
        instructions.Pages = new[]
        {
            "ЛЕБЁДКА\nНажмите обе боковые кнопки Grab одновременно — выйдет трос. Коснитесь крюком груза: зацеп автоматический. Повторное нажатие обеих Grab отпустит груз и уберёт трос.",
            "ЖЁСТКИЙ ЗАХВАТ\nПодведите открытые губки к грузу. Нажмите обе боковые кнопки Grab одновременно — захват закроется. Повторное нажатие обеих Grab откроет захват и отпустит груз.",
            "ГРУЗ ХРУПКИЙ\nЛетите плавно, не задевайте стены. Над зелёной площадкой остановитесь и отпустите груз с высоты 10–35 см от его низа. Сильный удар о землю или объект — провал миссии."
        };
        var pickup = Step<PickUpCargoStepData>(mission, "Cargo pickup");
        for (int i = 0; i < 3; i++)
        {
            var route = Step<FlyToPointStepData>(mission, "Cargo passage " + (i + 1));
            route.PointId = (MissionPointId)((int)MissionPointId.Checkpoint01 + i);
            route.Radius = .85f;
            route.RequireAttachedCargo = true;
            route.RequireGateCrossing = false;
        }
        Step<DeliverCargoStepData>(mission, "Cargo gentle delivery");
        mission.CompletionMessage = "Груз доставлен целым. Отличная работа!";
        EditorUtility.SetDirty(mission);
        var catalog = AssetDatabase.LoadAssetAtPath<FlightEnvironmentCatalog>(FlightEnvironmentSetup.CatalogPath);
        var data = new SerializedObject(catalog);
        var environments = data.FindProperty("environments");
        int index = -1;
        for (int i = 0; i < environments.arraySize; i++)
            if (environments.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue == "cargo-delivery") index = i;
        if (index < 0) { index = environments.arraySize; environments.arraySize++; }
        var entry = environments.GetArrayElementAtIndex(index);
        entry.FindPropertyRelative("id").stringValue = "cargo-delivery";
        entry.FindPropertyRelative("title").stringValue = "Доставка хрупкого груза";
        entry.FindPropertyRelative("description").stringValue = "Лабиринт с грузом и аккуратная выгрузка на площадку.";
        entry.FindPropertyRelative("scenePath").stringValue = ScenePath;
        var missions = data.FindProperty("missions");
        for (int i = 0; i < missions.arraySize; i++)
            if (missions.GetArrayElementAtIndex(i).FindPropertyRelative("mission").objectReferenceValue == mission)
                missions.GetArrayElementAtIndex(i).FindPropertyRelative("environmentId").stringValue = "cargo-delivery";
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(catalog);
        var scenes = EditorBuildSettings.scenes.ToList();
        if (!scenes.Any(s => s.path == ScenePath)) scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    private static T Step<T>(MissionDefinition mission, string name) where T : MissionStepData
    {
        var step = AssetDatabase.LoadAllAssetsAtPath(MissionPath).OfType<T>().FirstOrDefault(s => s.name == name);
        if (step == null) { step = ScriptableObject.CreateInstance<T>(); step.name = name; AssetDatabase.AddObjectToAsset(step, mission); }
        step.PlayCompletionSound = !(step is CargoHandlingStepData);
        step.CompletionMessage = step is CargoHandlingStepData ? "" : "Этап выполнен.";
        step.ObjectiveNotificationDuration = 10f;
        mission.Steps.Add(step);
        EditorUtility.SetDirty(step);
        return step;
    }

    private static Material Material(string name, Color color)
    {
        string path = "Assets/_GAME/Configs/" + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null) { material = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material, path); }
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Smoothness", .1f);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static GameObject Box(Transform parent, Material material, string name, Vector3 position, Vector3 scale)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.SetParent(parent, false);
        box.transform.position = position;
        box.transform.localScale = scale;
        box.GetComponent<Renderer>().sharedMaterial = material;
        box.isStatic = true;
        return box;
    }
}
#endif
