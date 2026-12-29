#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;
using TMPro;
using NUnit.Framework;

public static class CurvedTutorialPanelVerification
{
    [MenuItem("Tools/BAS VR/Verify/Curved tutorial buttons and grip")]
    public static void Verify() => Debug.Log(Run());

    public static string Run()
    {
        RenderTexture rendered=null;
        XRInteractionManager manager=null;
        XRGrabInteractable grab=null;
        XRDirectInteractor hand=null;
        var previous=SceneManager.GetActiveScene();
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        try {
        var root=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_GAME/Prefabs/UI/TutorialMissionPanel.prefab"),scene);
        PrefabUtility.UnpackPrefabInstance(root,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
        var view=root.GetComponent<TutorialMissionPanel>();
        var binding=new SerializedObject(view);
        var catalog=(TutorialCatalog)binding.FindProperty("catalog").objectReferenceValue;
        var panel=(RectTransform)binding.FindProperty("panel").objectReferenceValue;
        typeof(TutorialMissionPanel).GetMethod("OnCompleted",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(view,new object[]{catalog.Assembly.MissionName});
        panel.SetPositionAndRotation(new Vector3(0,1000,0),Quaternion.identity);panel.gameObject.SetActive(true);
        typeof(TutorialMissionPanel).GetField("_placed",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(view,true);
        var cameraGo=new GameObject("Ray Test Camera",typeof(Camera));SceneManager.MoveGameObjectToScene(cameraGo,scene);
        var camera=cameraGo.GetComponent<Camera>();camera.transform.position=new Vector3(0,1000,-2);camera.orthographic=true;camera.orthographicSize=.8f;camera.aspect=2;
        panel.GetComponent<Canvas>().worldCamera=camera;
        var eventGo=new GameObject("Test EventSystem",typeof(EventSystem));SceneManager.MoveGameObjectToScene(eventGo,scene);
        var raycaster=panel.GetComponent<CurvedScreenRaycaster>();
        var curve=panel.GetComponent<TutorialPanelCurve>();
        var source=AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_GAME/Prefabs/UI/CurvedScreen/ScreenSurface.asset");
        foreach(var v in source.vertices){
        float x=(v.x-source.bounds.center.x)*1200/source.bounds.size.x;
        Assert.AreEqual(v.z*1200/source.bounds.size.x,curve.Depth(x),.001f,"Contour differs from drone screen");
        }
        Assert.AreEqual(0,panel.GetComponentsInChildren<Camera>(true).Length);
        using(var geometry=new VertexHelper()){
                typeof(AlyxPanelGraphic).GetMethod("OnPopulateMesh",BindingFlags.NonPublic|BindingFlags.Instance,null,new[]{typeof(VertexHelper)},null).Invoke(panel.GetComponent<AlyxPanelGraphic>(),new object[]{geometry});
        panel.GetComponent<CurvedPanelMeshEffect>().ModifyMesh(geometry);
        for(int i=0;i<geometry.currentVertCount;i++){
        var v=new UIVertex();geometry.PopulateUIVertex(ref v,i);
        Assert.AreEqual(curve.Depth(v.position.x)+2,v.position.z,.01f,"Background is not curved");
        }
        }
        camera.scene=scene;rendered=new RenderTexture(1200,600,24);camera.targetTexture=rendered;Canvas.ForceUpdateCanvases();camera.Render();camera.targetTexture=null;Physics.SyncTransforms();
        foreach(var path in new[]{"CompletionActions/Finish","CompletionActions/Repeat","CustomizationOffer/Begin","CustomizationOffer/Skip","CompletionActions/Next","Reset panel position"}){
        if(path=="CompletionActions/Next") {
            typeof(TutorialMissionPanel).GetMethod("OnObjective",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(view,
                new object[]{new MissionObjectiveInfo(catalog.Assembly.MissionName,"","Test",0,catalog.Assembly.Steps.Count)});
            Canvas.ForceUpdateCanvases(); Physics.SyncTransforms();
            camera.targetTexture=rendered; camera.Render(); camera.targetTexture=null;
        }
        var target=(RectTransform)panel.Find(path);
        var local=panel.InverseTransformPoint(target.TransformPoint(target.rect.center));local.z=curve.Depth(local.x);
        var point=panel.TransformPoint(local);
        var pointer=new TrackedDeviceEventData(eventGo.GetComponent<EventSystem>()){rayPoints=new List<Vector3>{camera.transform.position,camera.transform.position+(point-camera.transform.position)*2},layerMask=~0};
        var hits=new List<RaycastResult>();raycaster.Raycast(pointer,hits);
        Assert.IsTrue(hits.Any(h=>h.gameObject==target.gameObject),"Curved ray missed "+path+" hits="+string.Join(",",hits.Select(h=>h.gameObject.name)));
        }
        VerifyMenuOcclusion(panel, camera, eventGo.GetComponent<EventSystem>(), scene, rendered);
        grab=panel.GetComponent<XRGrabInteractable>();
        foreach(var collider in grab.colliders){
        var center=collider.bounds.center;
        Assert.IsTrue(Physics.SphereCast(center-Vector3.forward*.2f,.005f,Vector3.forward,out var hit,.4f,1,QueryTriggerInteraction.Ignore)&&grab.colliders.Contains(hit.collider),"Grip invisible to configured Ignore-trigger caster: "+collider.name);
        }
        var managerGo=new GameObject("Test XR Manager",typeof(XRInteractionManager));SceneManager.MoveGameObjectToScene(managerGo,scene);
        typeof(XRGrabInteractable).GetMethod("Awake",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(grab,null);
        manager=managerGo.GetComponent<XRInteractionManager>();grab.interactionManager=manager;manager.RegisterInteractable((IXRInteractable)grab);
        foreach(var collider in grab.colliders)Assert.IsTrue(manager.TryGetInteractableForCollider(collider,out var owner)&&object.ReferenceEquals(owner,grab));
        var handGo=new GameObject("Test Grip Interactor",typeof(SphereCollider),typeof(XRDirectInteractor));SceneManager.MoveGameObjectToScene(handGo,scene);
        hand=handGo.GetComponent<XRDirectInteractor>();typeof(XRDirectInteractor).GetMethod("Awake",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(hand,null);hand.interactionManager=manager;manager.RegisterInteractor((IXRInteractor)hand);
        handGo.transform.position=grab.colliders[0].bounds.center;
        manager.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)grab);
        Assert.IsTrue(grab.isSelected,"XR Grip selection failed");
        manager.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)grab);
        Assert.IsFalse(grab.isSelected,"Grip release failed");
        return "PASS: curved buttons and XR grips; closer parts-menu button wins over tutorial, closer tutorial wins over parts menu.";
        } finally {if(manager!=null){if(hand!=null)manager.UnregisterInteractor((IXRInteractor)hand);if(grab!=null)manager.UnregisterInteractable((IXRInteractable)grab);}if(rendered!=null)UnityEngine.Object.DestroyImmediate(rendered);EditorSceneManager.CloseScene(scene,true);if(previous.IsValid()&&previous.isLoaded)SceneManager.SetActiveScene(previous);}
    }

    private static void VerifyMenuOcclusion(RectTransform panel, Camera camera, EventSystem events,
        Scene scene, RenderTexture rendered)
    {
        var target = (RectTransform)panel.Find("CompletionActions/Next");
        var curve = panel.GetComponent<TutorialPanelCurve>();
        var local = panel.InverseTransformPoint(target.TransformPoint(target.rect.center));
        local.z = curve.Depth(local.x);
        var point = panel.TransformPoint(local);
        var menu = new GameObject("Parts menu occlusion test", typeof(RectTransform), typeof(Canvas), typeof(TrackedDeviceGraphicRaycaster));
        SceneManager.MoveGameObjectToScene(menu, scene);
        var tutorialRaycaster = panel.GetComponent<CurvedScreenRaycaster>();
        var menuRaycaster = menu.GetComponent<TrackedDeviceGraphicRaycaster>();
        // UI raycasters are not automatically registered in this Edit Mode scene.
        typeof(TrackedDeviceGraphicRaycaster).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(menuRaycaster, null);
        var registered = RaycasterManager.GetRaycasters();
        if (!registered.Contains(tutorialRaycaster)) registered.Add(tutorialRaycaster);
        if (!registered.Contains(menuRaycaster)) registered.Add(menuRaycaster);
        try
        {
            var canvas = menu.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            canvas.sortingOrder = 0;
            menu.transform.rotation = panel.rotation;
            menu.transform.localScale = Vector3.one * .001f;
            ((RectTransform)menu.transform).sizeDelta = new Vector2(300, 180);
            var arrow = new GameObject("Parts next-page button", typeof(RectTransform), typeof(Image), typeof(Button));
            arrow.transform.SetParent(menu.transform, false);
            ((RectTransform)arrow.transform).sizeDelta = new Vector2(200, 120);
            var pointer = new TrackedDeviceEventData(events)
            {
                rayPoints = new List<Vector3> { camera.transform.position, camera.transform.position + (point - camera.transform.position) * 2f },
                layerMask = ~0
            };
            var hits = new List<RaycastResult>();
            foreach (float factor in new[] { .6f, 1.3f })
            {
                menu.transform.position = Vector3.LerpUnclamped(camera.transform.position, point, factor);
                Canvas.ForceUpdateCanvases(); Physics.SyncTransforms();
                camera.targetTexture = rendered; camera.Render(); camera.targetTexture = null;
                hits.Clear(); events.RaycastAll(pointer, hits);
                Assert.IsTrue(hits.Any(h => h.gameObject == target.gameObject), "Tutorial hit missing in overlap test: " +
                    string.Join(", ", hits.Select(h => h.gameObject.name)) + "; raycasters: " +
                    string.Join(", ", RaycasterManager.GetRaycasters().Select(r => r.name + " active=" + r.IsActive())));
                Assert.IsTrue(hits.Any(h => h.gameObject == arrow), "Parts menu hit missing in overlap test.");
                Assert.AreEqual(factor < 1 ? arrow : target.gameObject, hits[0].gameObject,
                    "More distant UI stole the ray; " + string.Join(", ", hits.Select(h => h.gameObject.name + " order=" + h.sortingOrder + " distance=" + h.distance)));
            }
        }
        finally
        {
            registered.Remove(tutorialRaycaster);
            registered.Remove(menuRaycaster);
            UnityEngine.Object.DestroyImmediate(menu);
        }
    }
}
#endif

