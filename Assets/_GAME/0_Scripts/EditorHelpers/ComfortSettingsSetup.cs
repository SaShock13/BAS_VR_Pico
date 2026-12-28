#if UNITY_EDITOR
using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;
using Object = UnityEngine.Object;

public static class ComfortSettingsSetup
{
    [MenuItem("Tools/BAS VR/Comfort/Set Up")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        foreach (var path in new[] { "Assets/Scenes/BootMenu.unity", MenuNavigationService.ConstructorScenePath,
            "Assets/Scenes/FlightScenes/FlightCoreScene.unity" })
            WithScene(path, scene => {
                foreach (var menu in Components<GraphicsSettingsPageView>(scene)) BuildMenu(menu);
                foreach (var rig in Components<Unity.XR.CoreUtils.XROrigin>(scene)) BindRig(rig);
            });
        foreach (var path in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes/ConstructorScene" })
            .Select(AssetDatabase.GUIDToAssetPath).Where(p => p.Contains("AssemblyEnvironment_")))
            WithScene(path, BuildSurfaces);
    }

    private static T[] Components<T>(Scene scene) where T : Component => scene.GetRootGameObjects()
        .SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();
    private static void WithScene(string path, Action<Scene> action)
    {
        var scene = SceneManager.GetSceneByPath(path); bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try { action(scene); EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Cannot save " + path); }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }

    private static void BindRig(Unity.XR.CoreUtils.XROrigin rig)
    {
        var controllers = rig.GetComponentsInChildren<ControllerInputActionManager>(true);
        var move = rig.GetComponentInChildren<ContinuousMoveProvider>(true);
        if (controllers.Length != 2 || !move) throw new InvalidOperationException("Incomplete rig: " + rig.name);
        var view = rig.GetComponent<ComfortLocomotionView>() ?? rig.gameObject.AddComponent<ComfortLocomotionView>();
        var data = new SerializedObject(view);
        data.FindProperty("leftController").objectReferenceValue = controllers.Single(c=>c.name.Contains("Left"));
        data.FindProperty("rightController").objectReferenceValue = controllers.Single(c=>c.name.Contains("Right"));
        data.FindProperty("move").objectReferenceValue = move;
        data.FindProperty("smoothTurn").objectReferenceValue = rig.GetComponentInChildren<ContinuousTurnProvider>(true);
        data.FindProperty("snapTurn").objectReferenceValue = rig.GetComponentInChildren<SnapTurnProvider>(true);
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void BuildSurfaces(Scene scene)
    {
        int count = 0;
        foreach (var area in Components<ComfortTeleportationArea>(scene).Where(a=>!a.gameObject.activeInHierarchy))
            Object.DestroyImmediate(area);
        foreach (var collider in Components<Collider>(scene).Where(c => c.enabled && c.gameObject.activeInHierarchy &&
            (c is TerrainCollider || c.name == "Floor" || c.name == "Floor (1)" || c.name == "ColliderFloor")))
        {
            var area = collider.GetComponent<ComfortTeleportationArea>() ?? collider.gameObject.AddComponent<ComfortTeleportationArea>();
            area.colliders.Clear(); area.colliders.Add(collider);
            area.interactionLayers = (InteractionLayerMask)(1 << 31);
            area.matchOrientation = MatchOrientation.WorldSpaceUp;
            area.matchDirectionalInput = false;
            area.filterSelectionByHitNormal = true;
            area.upNormalToleranceDegrees = 35;
            area.teleportTrigger = BaseTeleportationInteractable.TeleportTrigger.OnSelectExited;
            EditorUtility.SetDirty(area); count++;
        }
        if (count == 0) throw new InvalidOperationException("No walkable surfaces in " + scene.path);
        Debug.Log("Comfort: " + count + " surfaces in " + scene.path);
    }

    private static void BuildMenu(GraphicsSettingsPageView view)
    {
        var data = new SerializedObject(view);
        if (data.FindProperty("comfortPage").objectReferenceValue) return;
        var controls = data.FindProperty("settingsControls");
        var entries = Enumerable.Range(0, controls.arraySize).Select(i=>controls.GetArrayElementAtIndex(i).objectReferenceValue as GameObject)
            .Where(x=>x).OrderByDescending(x=>((RectTransform)x.transform).anchoredPosition.y).ToList();
        var back = entries.First(x=>x.GetComponent<Button>() && (x.name=="Back" || x.name=="Cancel" || x.name=="Назад"));
        var page = new GameObject("ComfortPage", typeof(RectTransform)); page.transform.SetParent(back.transform.parent,false);
        Place((RectTransform)page.transform,0, new Vector2(740,450));
        var title = Object.Instantiate(back.GetComponentInChildren<TMP_Text>(true), page.transform,false);
        title.text="Комфорт"; title.raycastTarget=false; Place((RectTransform)title.transform,195,new Vector2(720,50));
        var movement = Button(back,page.transform,"Movement","Перемещение",125);
        var turning = Button(back,page.transform,"Turning","Поворот",-25);
        var walk = Slider(back,page.transform,"WalkSpeed",55,.5f,4,false,out var walkLabel);
        var turn = Slider(back,page.transform,"TurnSpeed",-95,15,120,false,out var turnLabel);
        var angle = Slider(back,page.transform,"SnapAngle",-95,1,3,true,out var angleLabel);
        var pageBack = Button(back,page.transform,"Back","Назад",-190);
        UnityEventTools.AddPersistentListener(pageBack.onClick,view.CloseComfort);
        var binding = page.AddComponent<ComfortSettingsPageView>(); var b = new SerializedObject(binding);
        foreach(var pair in new (string, Object)[] { ("movement",movement),("turning",turning),
            ("movementLabel",movement.GetComponentInChildren<TMP_Text>(true)),("turningLabel",turning.GetComponentInChildren<TMP_Text>(true)),
            ("walkSpeed",walk),("turnSpeed",turn),("snapAngle",angle),("walkLabel",walkLabel),("turnLabel",turnLabel),("angleLabel",angleLabel) })
            b.FindProperty(pair.Item1).objectReferenceValue=pair.Item2;
        b.ApplyModifiedPropertiesWithoutUndo();
        var entry=Button(back,back.transform.parent,"Comfort","Комфорт",0).gameObject;
        UnityEventTools.AddPersistentListener(entry.GetComponent<Button>().onClick,view.OpenComfort);
        float top=((RectTransform)entries.First().transform).anchoredPosition.y;
        float bottom=data.FindProperty("controllerChoiceY").floatValue;
        entries.Insert(entries.Count-1,entry); float spacing=(top-bottom)/entries.Count;
        for(int i=0;i<entries.Count;i++) Place((RectTransform)entries[i].transform,top-i*spacing,new Vector2(650,Mathf.Min(46,spacing-4)));
        controls.arraySize=entries.Count;
        for(int i=0;i<entries.Count;i++) controls.GetArrayElementAtIndex(i).objectReferenceValue=entries[i];
        data.FindProperty("comfortPage").objectReferenceValue=page; data.ApplyModifiedPropertiesWithoutUndo();
        page.SetActive(false);
    }

    private static Button Button(GameObject template, Transform parent, string name, string text, float y)
    {
        var item=Object.Instantiate(template,parent,false); item.name=name;
        item.GetComponentInChildren<TMP_Text>(true).text=text;
        Place((RectTransform)item.transform,y,new Vector2(700,50));
        var button=item.GetComponent<Button>(); button.onClick=new Button.ButtonClickedEvent(); item.SetActive(true); return button;
    }

    internal static Slider Slider(GameObject textTemplate,Transform parent,string name,float y,float min,float max,bool whole,out TMP_Text label)
    {
        var row=new GameObject(name+"Row",typeof(RectTransform)); row.transform.SetParent(parent,false);
        Place((RectTransform)row.transform,y,new Vector2(700,80));
        label=Object.Instantiate(textTemplate.GetComponentInChildren<TMP_Text>(true),row.transform,false);
        label.raycastTarget=false; label.fontSize=24; Place((RectTransform)label.transform,23,new Vector2(700,34));
        var slider=new GameObject(name,typeof(RectTransform),typeof(UnityEngine.UI.Slider)).GetComponent<Slider>();
        slider.transform.SetParent(row.transform,false);
        var track=new GameObject("Track",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
        track.transform.SetParent(slider.transform,false);
        Place((RectTransform)track.transform,0,new Vector2(640,36));
        track.color=new Color(.18f,.22f,.24f,1);
        var handle=new GameObject("Handle",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
        handle.transform.SetParent(slider.transform,false); handle.color=new Color(.94f,.65f,.2f,1);
        var handleRect=(RectTransform)handle.transform; handleRect.sizeDelta=new Vector2(28,36);
        slider.handleRect=handleRect; slider.targetGraphic=handle;
        slider.onValueChanged=new Slider.SliderEvent(); slider.minValue=min; slider.maxValue=max; slider.wholeNumbers=whole;
        slider.interactable=true; Place((RectTransform)slider.transform,-16,new Vector2(640,36));
        slider.gameObject.SetActive(true); return slider;
    }
    private static void Place(RectTransform rect,float y,Vector2 size)
    { rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f); rect.anchoredPosition=new Vector2(0,y); rect.sizeDelta=size; }
}
#endif
