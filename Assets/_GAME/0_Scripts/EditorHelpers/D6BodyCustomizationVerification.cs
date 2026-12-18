#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Zenject;

public static class D6BodyCustomizationVerification
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Tools/BAS VR/Verify D6 Body Customization")]
    public static void Run() => VerifyPrefab(D6BodyCustomizationSetup.BodyPath);

    public static void VerifyPrefab(string prefabPath, string plateName = "R2_FrameBottomPlate")
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode,"Edit Mode verification only.");
        VerifyMath();
        var scene = EditorSceneManager.NewPreviewScene();
        using var bus = new EventBus(new Logger(),new DiContainer()); bus.Initialize();
        var config = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath).GetComponent<PartViewConfigLink>().Config);
        config.HasConstantMaterial = true;
        BodyCustomizationService service = null; InspectorService inspector = null;
        try
        {
            var mountConfig = AssetDatabase.FindAssets("t:Prefab",new[]{NewPartsMigration.Root})
                .Select(g=>AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(g=>g.name == plateName && g.GetComponent<PartViewConfigLink>()?.Config?.PartType == PartType.BottomPlate)
                .First(g=>g.GetComponentsInChildren<SocketView>(true).Any(s=>s.AllowedTypes.Contains(PartType.Body)))
                .GetComponent<PartViewConfigLink>().Config;
            var configs = new PartConfigRepository(new[]{config,mountConfig});
            var views = new PartViewRegistry(bus); var selection = new SelectionService();
            var assembly = new Clean_AssemblySystem(bus,new Logger(),configs,null,views,new DiContainer(),null,selection,null,null);
            typeof(Clean_AssemblySystem).GetField("_userActivity",Hidden).SetValue(assembly,new Activity()); assembly.Initialize();
            var states = (Dictionary<string,PartDomainState>)typeof(Clean_AssemblySystem).GetField("_parts",Hidden).GetValue(assembly);
            var body = ArmCoverPrototypeVerification.Create(config,"body",scene,bus,assembly,views,states);
            var copy = ArmCoverPrototypeVerification.Create(config,"copy",scene,bus,assembly,views,states);
            var mount = ArmCoverPrototypeVerification.Create(mountConfig,"mount",scene,bus,assembly,views,states);
            var custom = body.GetComponent<CustomizableBody>(); var other = copy.GetComponent<CustomizableBody>();
            var sourceVertices = custom.SourceMesh.vertices;
            Require(custom.Shell.gameObject.activeInHierarchy && custom.Shell.GetComponent<Renderer>().enabled,
                "Spawned body shell is invisible/disabled.");
            var acquisition = mount.GetSocketByType(PartType.Body);
            body.transform.SetPositionAndRotation(acquisition.transform.position, acquisition.transform.rotation);
            var trigger = acquisition.GetComponent<SphereCollider>();
            Require(acquisition.GetComponent<HoverOnlySocketInteractor>().IsMountCandidate(body.transform), "Body pivot is outside acquisition region at snap pose.");
            Require(custom.Shell.GetComponentsInChildren<BoxCollider>().Where(c=>c.enabled).Any(c=>Physics.ComputePenetration(
                trigger,trigger.transform.position,trigger.transform.rotation,c,c.transform.position,c.transform.rotation,out _,out _)),
                "Socket cannot physically hover this body's colliders at snap pose.");
            body.transform.position = new Vector3(3,2,1);
            service = new BodyCustomizationService(assembly,views,bus); service.Initialize();
            int snapshots=0,geometry=0;
            using var snap=bus.Subscribe<AssemblyChangedEvent>(_=>snapshots++);
            using var geo=bus.Subscribe<AssemblyGeometryChangedEvent>(_=>geometry++);
            Require(service.TryOpen("body",out var session),"D6 body session not available.");
            var requested=BodyCustomizationState.Default;
            requested.Scale=new Vector3(1.2f,.9f,1.3f); requested.Offset=new Vector3(.003f,.004f,.005f); requested.EulerAngles=new Vector3(5,10,15);
            requested.NoseScale=new Vector3(1.6f,1.2f,1.4f);
            Require(service.Preview(session,requested),"D6 preview was rejected.");
            Require(body.transform.localScale==requested.Scale&&Vector3.Distance(body.transform.position,new Vector3(3,2,1)+requested.Offset)<1e-6f,
                "Whole-body scale/translation did not preserve independent axes.");
            Require(Quaternion.Angle(body.transform.localRotation,Quaternion.Euler(requested.EulerAngles))<.001f,"Whole-body rotation failed.");
            Require(snapshots==0&&geometry==0,"Drag preview published global geometry/snapshot events.");
            Require(other.Shell.sharedMesh==other.SourceMesh&&custom.SourceMesh.vertices.SequenceEqual(sourceVertices),"Deformation modified another instance or the source asset.");
            var altered=custom.Shell.sharedMesh.vertices;
            Require(altered.Where((p,i)=>Vector3.Distance(p,sourceVertices[i])>.0001f).Any(),"Regional scale did not deform vertices.");
            Require(custom.Shell.sharedMesh.normals.All(n=>!float.IsNaN(n.x)&&Mathf.Abs(n.magnitude-1)<.001f),"Deformed normals invalid.");
            bus.Publish(new CommitBodyCustomizationRequest{InstanceId="body",Timestamp=DateTime.UtcNow});
            Require(snapshots==1&&geometry==1,"Regional drag did not commit exactly once.");
            var collider=custom.Shell.GetComponent<BoxCollider>();
            Require(collider.size==custom.CurrentBounds.size&&body.LocalMountingBounds.size==custom.CurrentBounds.size,"Collider/mounting bounds stale after deformation.");
            var boxes=custom.Shell.GetComponentsInChildren<BoxCollider>().Where(c=>c.enabled&&!c.isTrigger).ToArray();
            Require(!collider.enabled&&boxes.Length==4,"Body must use four enabled collider sections.");
            foreach(var vertex in custom.Shell.sharedMesh.vertices) Require(boxes.Any(c=>new Bounds(c.center,c.size+Vector3.one*.0001f).Contains(vertex)),"Body vertex outside compound collider.");
            var save=JsonUtility.FromJson<PartSaveData>(JsonUtility.ToJson(PartMapper.ToSaveData(states["body"],body.transform)));
            Require(save.HasBodyCustomization&&PartMapper.ToDomain(save).BodyCustomization.Same(requested),"Body customization did not round-trip through JSON.");
            PartMapper.ApplyToView(save,copy,views);
            Require(other.Shell.sharedMesh.vertices.SequenceEqual(altered)&&copy.transform.localScale==body.transform.localScale,
                "Restored body shape differs from its saved geometry.");
            var socket=mount.GetSocketByType(PartType.Body);
            void Attach()=>bus.Publish(new PartSocketAttachRequest{PartInstanceId="body",AttachedPartId="mount",AttachedSocketId=socket.SocketId,Timestamp=DateTime.UtcNow});
            Attach();
            Require(Vector3.Distance(body.transform.localPosition,requested.Offset)<1e-6f&&Quaternion.Angle(body.transform.localRotation,Quaternion.Euler(requested.EulerAngles))<.001f,
                "Body fit pose lost on socket installation.");
            bus.Publish(new PartSocketDetachRequest{PartInstanceId="body",Timestamp=DateTime.UtcNow}); Attach();
            Require(Vector3.Distance(body.transform.localPosition,requested.Offset)<1e-6f,"Body fit pose lost on reinstallation.");
            service.TryOpen("body",out session); requested.NoseScale=new Vector3(float.NaN,1,1);
            Require(!service.Preview(session,requested),"Non-finite body shape accepted.");
            requested=session.Current;requested.NoseScale=new Vector3(-1,5,0);
            service.Preview(session,requested);
            Require(session.Current.NoseScale==new Vector3(.5f,2,.5f),"Regional scale limits failed.");
            bus.Publish(new CommitBodyCustomizationRequest{InstanceId="body",Timestamp=DateTime.UtcNow});
            service.Preview(session,BodyCustomizationState.Default);
            bus.Publish(new CommitBodyCustomizationRequest{InstanceId="body",Timestamp=DateTime.UtcNow});
            inspector=new InspectorService(selection,assembly,bus,configs);
            VerifyPanelAndHandles(scene,body,service,bus,inspector,selection);
            service.TryOpen("body",out session); var reset=BodyCustomizationState.Default;
            service.Preview(session,reset); bus.Publish(new CommitBodyCustomizationRequest{InstanceId="body",Timestamp=DateTime.UtcNow});
            Require(custom.Shell.sharedMesh.vertices.Where((p,i)=>Vector3.Distance(p,sourceVertices[i])>1e-6f).Count()==0,
                "Reset accumulated deformation instead of recovering the original mesh.");
            service.Dispose();service=null;
            Require(bus.GetSubscriberCount<SetBodyCustomizationRequest>()==0&&bus.GetSubscriberCount<CommitBodyCustomizationRequest>()==0,"Body service subscription leak.");
        }
        finally {inspector?.Dispose();service?.Dispose();EditorSceneManager.ClosePreviewScene(scene);UnityEngine.Object.DestroyImmediate(config);}
        Debug.Log("PASS " + System.IO.Path.GetFileNameWithoutExtension(prefabPath) + ": C2 transitions, monotonic length, isolated mesh copies, independent transforms, regional XYZ deformation, normals/colliders, JSON restore, reattach, panel modes, 18 XR handle drags and reset.");
    }

    private static void VerifyMath()
    {
        var b=new Bounds(Vector3.zero,new Vector3(.08f,.08f,.22f));var s=BodyCustomizationState.Default;
        for(int i=0;i<=100;i++)
        {
            var p=new Vector3(.025f,.02f,Mathf.Lerp(-.11f,.11f,i/100f));
            Require(Vector3.Distance(p,BodyShapeMath.Deform(p,b,s,out _,out _))<1e-6f,"Default shape changes the mesh.");
        }
        s.TailScale=new Vector3(.5f,2,.5f);s.MiddleScale=new Vector3(2,.5f,2);s.NoseScale=new Vector3(.5f,2,.5f);
        foreach(float t in new[]{.15f,.5f,.85f})
        {
            BodyShapeMath.ScaleAt(t-.00001f,s,out var a,out var da); BodyShapeMath.ScaleAt(t+.00001f,s,out var c,out var dc);
            Require(Vector3.Distance(a,c)<.00001f&&Vector3.Distance(da,dc)<.0001f,"Abrupt transition at a body region boundary.");
        }
        float previous=BodyShapeMath.LongitudinalIntegral(0,s);
        for(int i=1;i<=200;i++){float value=BodyShapeMath.LongitudinalIntegral(i/200f,s);Require(value>previous,"Section scaling inverted the longitudinal mesh order.");previous=value;}
    }

    private static void VerifyPanelAndHandles(Scene scene,DronePartView body,BodyCustomizationService service,IEventBus bus,InspectorService inspector,SelectionService selection)
    {
        var root=new GameObject("BodyUIVerification");SceneManager.MoveGameObjectToScene(root,scene);
        var ui=root.AddComponent<BodyCustomizationView>();var panel=root.AddComponent<PartPanelUI>();
        void Set(string field,object value)=>typeof(BodyCustomizationView).GetField(field,Hidden).SetValue(ui,value);
        GameObject Child(string name){var go=new GameObject(name);go.transform.SetParent(root.transform,false);return go;}
        TMP_Text Text(string name){var go=new GameObject(name,typeof(RectTransform),typeof(TextMeshProUGUI));go.transform.SetParent(root.transform,false);return go.GetComponent<TMP_Text>();}
        Button[] Buttons(int n){var result=new Button[n];for(int i=0;i<n;i++){var go=new GameObject("Button"+i,typeof(RectTransform),typeof(CanvasRenderer),typeof(Image),typeof(Button));go.transform.SetParent(root.transform,false);result[i]=go.GetComponent<Button>();result[i].targetGraphic=go.GetComponent<Image>();}return result;}
        var controls=Child("Controls");var content=Child("Content");content.transform.SetParent(controls.transform,false);var standard=Child("Standard");var gizmo=Child("Gizmo").transform;
        var handles=new BodyEditHandle[3];var filters=new MeshFilter[3];
        for(int i=0;i<3;i++){var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.transform.SetParent(gizmo,false);filters[i]=go.GetComponent<MeshFilter>();handles[i]=go.AddComponent<BodyEditHandle>();typeof(BodyEditHandle).GetField("axis",Hidden).SetValue(handles[i],i);}
        Set("partPanel",panel);Set("controls",controls);Set("content",content);Set("standardSections",new[]{standard});Set("title",Text("Title"));Set("values",Text("Values"));Set("handleLabel",Text("Handles"));Set("modeButtons",Buttons(3));Set("regionButtons",Buttons(4));Set("gizmo",gizmo);Set("handles",handles);Set("handleFilters",filters);Set("handleMeshes",new[]{filters[0].sharedMesh,filters[0].sharedMesh,filters[0].sharedMesh});
        ui.Construct(inspector,service,bus);selection.Select(new SelectionTarget(SelectionType.Part,"body"));
        Require(controls.activeSelf&&standard.activeSelf&&!content.activeSelf,"Body must open in material mode.");
        ui.ToggleProperties();Require(!standard.activeSelf&&content.activeSelf,"Material/body mode switch failed.");
        var hand=Child("Hand").AddComponent<XRDirectInteractor>();int drags=0;
        for(int region=0;region<4;region++)
        {
            if(region==0)ui.Whole();else if(region==1)ui.Nose();else if(region==2)ui.Middle();else ui.Tail();
            for(int mode=0;mode<(region==0?3:1);mode++)
            {
                if(mode==0)ui.ScaleMode();else if(mode==1)ui.MoveMode();else ui.RotateMode();
                ui.ToggleGizmo();
                for(int axis=0;axis<3;axis++)
                {
                    service.TryOpen("body",out var before);var h=handles[axis];hand.transform.position=h.transform.position;
                    typeof(BodyEditHandle).GetMethod("OnSelectEntered",Hidden|BindingFlags.DeclaredOnly).Invoke(h,new object[]{new SelectEnterEventArgs{interactorObject=hand,interactableObject=h}});
                    var frame=(BodyDragFrame)typeof(BodyEditHandle).GetField("_frame",Hidden).GetValue(h);
                    if(mode==2)hand.transform.position=frame.Pivot+Quaternion.AngleAxis(12,frame.Direction)*(hand.transform.position-frame.Pivot);
                    else hand.transform.position+=frame.Direction*frame.Units*(mode==0?.07f:.002f);
                    h.ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
                    service.TryOpen("body", out var visible);
                    hand.transform.position = Vector3.one * -20;
                    typeof(BodyEditHandle).GetMethod("OnSelectExited",Hidden|BindingFlags.DeclaredOnly).Invoke(h,new object[]{new SelectExitEventArgs{interactorObject=hand,interactableObject=h}});
                    service.TryOpen("body",out var after);
                    Require(after.Current.Same(visible.Current), "Release changed the last visible handle value.");
                    var old=mode==0?before.Current.RegionScale((BodyEditRegion)region):mode==1?before.Current.Offset:before.Current.EulerAngles;
                    var current=mode==0?after.Current.RegionScale((BodyEditRegion)region):mode==1?after.Current.Offset:after.Current.EulerAngles;
                    Require(Mathf.Abs(current[axis]-old[axis])>.0001f,"XR body handle did not change its axis: region "+region+" mode "+mode+" axis "+axis);
                    for(int other=0;other<3;other++)if(other!=axis)Require(Mathf.Abs(current[other]-old[other])<.001f,"XR body handle changed another axis.");
                    drags++;
                }
                ui.ToggleGizmo();
            }
        }
        Require(drags==18,"Incomplete XR handle coverage.");
        selection.Clear();Require(!controls.activeSelf&&standard.activeSelf&&!gizmo.gameObject.activeSelf,"Body panel/gizmo stayed active after deselection.");
    }

    private static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    private sealed class Activity:IUserActivityService{public float IdleTime=>0;public void NotifyActivity(){}}
    private sealed class Logger:IAppLogger{public bool IsDebugEnabled=>false;public void Initialize(){}public void Log(string message){}public void LogWarning(string message){}public void LogError(string message)=>throw new InvalidOperationException(message);}
}
#endif



