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
        foreach(var path in new[]{"CompletionActions/Finish","CompletionActions/Repeat","CustomizationOffer/Begin","CustomizationOffer/Skip","Reset panel position"}){
        var target=(RectTransform)panel.Find(path);
        var local=panel.InverseTransformPoint(target.TransformPoint(target.rect.center));local.z=curve.Depth(local.x);
        var point=panel.TransformPoint(local);
        var pointer=new TrackedDeviceEventData(eventGo.GetComponent<EventSystem>()){rayPoints=new List<Vector3>{camera.transform.position,camera.transform.position+(point-camera.transform.position)*2},layerMask=~0};
        var hits=new List<RaycastResult>();raycaster.Raycast(pointer,hits);
        Assert.IsTrue(hits.Any(h=>h.gameObject==target.gameObject),"Curved ray missed "+path+" hits="+string.Join(",",hits.Select(h=>h.gameObject.name)));
        }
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
        return "PASS: curved ray hits Finish/Repeat/Begin/Skip/Reset; all eight solid grips detected with Ignore-trigger casts; XR manager maps colliders and selects/releases panel.";
        } finally {if(manager!=null){if(hand!=null)manager.UnregisterInteractor((IXRInteractor)hand);if(grab!=null)manager.UnregisterInteractable((IXRInteractable)grab);}if(rendered!=null)UnityEngine.Object.DestroyImmediate(rendered);EditorSceneManager.CloseScene(scene,true);if(previous.IsValid()&&previous.isLoaded)SceneManager.SetActiveScene(previous);}
    }
}
#endif

