#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.UI;

public static class D6BodyCustomizationSetup
{
    public const string BodyPath = "Assets/_GAME/Prefabs/NewParts/Bodies/D6Body.prefab";
    public const string MeshPath = "Assets/_GAME/Prefabs/NewParts/Bodies/D6Body_CustomizationMesh.asset";
    private const string MenuPath = "Assets/_GAME/Prefabs/UI/AssemblyMenu.prefab";
    private static TMP_FontAsset Font => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_GAME/Art/MainMenu/AssemblyProjectFont.asset");

    [MenuItem("Tools/BAS VR/Setup D6 Body Customization")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
            throw new InvalidOperationException("Exit Play and Prefab Mode first.");
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/ConstructorScene.unity") throw new InvalidOperationException("Open ConstructorScene.");
        var prototype = UnityEngine.Object.FindObjectsByType<PartViewConfigLink>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Single(p => p.name == "D6Body" && p.GetComponent<Rigidbody>() != null);
        var filter = prototype.GetComponentInChildren<MeshFilter>(true);
        var materials = filter.GetComponent<MeshRenderer>().sharedMaterials;
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        if (mesh == null)
        {
            var matrix = prototype.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            mesh = BuildMesh(filter.sharedMesh, matrix);
            AssetDatabase.CreateAsset(mesh, MeshPath);
        }
        var root = PrefabUtility.LoadPrefabContents(BodyPath);
        try
        {
            // Preserve the scene author's measured proportions and all child attachment anchors.
            foreach (var target in root.GetComponentsInChildren<Transform>(true))
            {
                if (target == root.transform) continue;
                var path = AnimationUtility.CalculateTransformPath(target, root.transform);
                var authored = prototype.transform.Find(path);
                if (authored == null) continue;
                target.SetLocalPositionAndRotation(authored.localPosition, authored.localRotation);
                target.localScale = authored.localScale;
            }
            ConfigureBody(root, mesh, materials);
            PrefabUtility.SaveAsPrefabAsset(root, BodyPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        ConfigureBody(prototype.gameObject, mesh, materials);
        var registration = prototype.GetComponent<SceneAssemblyPart>();
        if (registration == null) registration = Undo.AddComponent<SceneAssemblyPart>(prototype.gameObject);
        var reg = new SerializedObject(registration);
        reg.FindProperty("config").objectReferenceValue = prototype.Config; reg.ApplyModifiedProperties();
        prototype.Config.LocalCenterOfMass = mesh.bounds.center;
        EditorUtility.SetDirty(prototype.Config);
        UpdateMenu(prototype.Config, mesh, materials);
        BuildPanel();
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        Debug.Log($"D6 body ready: {mesh.vertexCount} vertices, {mesh.triangles.Length / 3} triangles, bounds {mesh.bounds.size}.");
    }

    public static void ConfigureBody(GameObject root, Mesh mesh, Material[] materials)
    {
        foreach (var old in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (old.name == "CustomizableShell") continue;
            var renderer = old.GetComponent<MeshRenderer>();
            if (renderer != null) UnityEngine.Object.DestroyImmediate(renderer);
            foreach (var collider in old.GetComponents<Collider>()) if (!collider.isTrigger) UnityEngine.Object.DestroyImmediate(collider);
            UnityEngine.Object.DestroyImmediate(old);
        }
        var shell = root.transform.Find("CustomizableShell");
        if (shell == null) { shell = new GameObject("CustomizableShell").transform; shell.SetParent(root.transform, false); }
        shell.gameObject.SetActive(true);
        shell.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity); shell.localScale = Vector3.one; shell.gameObject.layer = root.layer;
        var filter = shell.GetComponent<MeshFilter>(); if (filter == null) filter = shell.gameObject.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        var mr = shell.GetComponent<MeshRenderer>(); if (mr == null) mr = shell.gameObject.AddComponent<MeshRenderer>();
        mr.sharedMaterials = materials;
        var box = shell.GetComponent<BoxCollider>(); if (box == null) box = shell.gameObject.AddComponent<BoxCollider>();
        box.center = mesh.bounds.center; box.size = mesh.bounds.size;
        var grab = root.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        grab.colliders.Clear(); grab.colliders.Add(box);
        var body = root.GetComponent<CustomizableBody>(); if (body == null) body = root.AddComponent<CustomizableBody>();
        var so = new SerializedObject(body);
        so.FindProperty("shell").objectReferenceValue = filter;
        so.FindProperty("sourceMesh").objectReferenceValue = mesh;
        so.FindProperty("bodyCollider").objectReferenceValue = box; so.ApplyModifiedPropertiesWithoutUndo();
        D6BodyInteractionFixSetup.ConfigureColliders(root);
        var com = root.GetComponentInChildren<CenterOfMassMarker>(true);
        if (com != null) com.transform.position = root.transform.TransformPoint(mesh.bounds.center);
    }

    private struct Vertex
    {
        public Vector3 Position, Normal;
        public Vector2 UV;
        public static Vertex Lerp(Vertex a, Vertex b, float t) => new Vertex
        { Position = Vector3.LerpUnclamped(a.Position, b.Position, t), Normal = Vector3.LerpUnclamped(a.Normal, b.Normal, t).normalized, UV = Vector2.LerpUnclamped(a.UV, b.UV, t) };
    }

    // Clip long triangles at shared longitudinal planes once in the editor. Runtime changes
    // only vertex attributes, retaining UV seams, authored normals and a fixed mobile budget.
    public static Mesh BuildMesh(Mesh source, Matrix4x4 matrix, int slices = 24)
    {
        var input = source.vertices; var normalInput = source.normals; var uvInput = source.uv;
        var normalMatrix = matrix.inverse.transpose;
        var data = new Vertex[input.Length]; var bounds = new Bounds(matrix.MultiplyPoint3x4(input[0]), Vector3.zero);
        for (int i = 0; i < input.Length; i++)
        {
            data[i] = new Vertex { Position = matrix.MultiplyPoint3x4(input[i]), Normal = normalMatrix.MultiplyVector(normalInput[i]).normalized,
                UV = uvInput.Length == input.Length ? uvInput[i] : Vector2.zero };
            bounds.Encapsulate(data[i].Position);
        }
        float step = bounds.size.z / slices;
        var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var uv = new List<Vector2>();
        var lookup = new Dictionary<(int,int,int,int,int,int,int,int),int>();
        var submeshes = new List<int>[source.subMeshCount];
        int Add(Vertex v)
        {
            var p = v.Position; var n = v.Normal;
            var key = (Mathf.RoundToInt(p.x * 1000000), Mathf.RoundToInt(p.y * 1000000), Mathf.RoundToInt(p.z * 1000000),
                Mathf.RoundToInt(n.x * 10000), Mathf.RoundToInt(n.y * 10000), Mathf.RoundToInt(n.z * 10000),
                Mathf.RoundToInt(v.UV.x * 100000), Mathf.RoundToInt(v.UV.y * 100000));
            if (lookup.TryGetValue(key, out int index)) return index;
            index = vertices.Count; lookup.Add(key, index); vertices.Add(p); normals.Add(n); uv.Add(v.UV); return index;
        }
        int triangles = 0;
        for (int sub = 0; sub < source.subMeshCount; sub++)
        {
            var output = submeshes[sub] = new List<int>();
            var indices = source.GetTriangles(sub);
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = data[indices[i]]; var b = data[indices[i+1]]; var c = data[indices[i+2]];
                int first = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.Position.z, b.Position.z, c.Position.z) - bounds.min.z) / step), 0, slices-1);
                int last = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(a.Position.z, b.Position.z, c.Position.z) - bounds.min.z) / step), 0, slices-1);
                for (int slice = first; slice <= last; slice++)
                {
                    var polygon = Clip(new List<Vertex> { a,b,c }, bounds.min.z + slice * step, true);
                    polygon = Clip(polygon, bounds.min.z + (slice+1)*step, false);
                    for (int k = 1; k+1 < polygon.Count; k++)
                    {
                        if (Vector3.Cross(polygon[k].Position-polygon[0].Position, polygon[k+1].Position-polygon[0].Position).sqrMagnitude < 1e-18f) continue;
                        output.Add(Add(polygon[0])); output.Add(Add(polygon[k])); output.Add(Add(polygon[k+1])); triangles++;
                    }
                }
            }
        }
        if (triangles > 10000) throw new InvalidOperationException("Body mesh exceeded the 10k triangle budget: " + triangles);
        var mesh = new Mesh { name = "D6Body_CustomizationMesh" };
        mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uv); mesh.subMeshCount = submeshes.Length;
        for (int sub = 0; sub < submeshes.Length; sub++) mesh.SetTriangles(submeshes[sub], sub);
        mesh.RecalculateBounds(); mesh.RecalculateTangents(); return mesh;
    }

    private static List<Vertex> Clip(List<Vertex> input, float z, bool above)
    {
        var output = new List<Vertex>();
        if (input.Count == 0) return output;
        var previous = input[input.Count-1]; bool wasInside = above ? previous.Position.z >= z : previous.Position.z <= z;
        foreach (var current in input)
        {
            bool inside = above ? current.Position.z >= z : current.Position.z <= z;
            if (inside != wasInside)
            {
                float t = (z - previous.Position.z) / (current.Position.z - previous.Position.z);
                var intersection = Vertex.Lerp(previous, current, t); intersection.Position.z = z; output.Add(intersection);
            }
            if (inside) output.Add(current);
            previous = current; wasInside = inside;
        }
        return output;
    }

    public static void UpdateMenu(PartConfig config, Mesh mesh, Material[] materials)
    {
        var root = PrefabUtility.LoadPrefabContents(MenuPath);
        try
        {
            var link = root.GetComponentsInChildren<PartViewConfigLink>(true).Single(l => l.Config == config);
            var rotation = link.transform.Find("PreviewRotation");
            foreach (Transform child in rotation.Cast<Transform>().ToArray()) UnityEngine.Object.DestroyImmediate(child.gameObject);
            rotation.localRotation = Quaternion.identity;
            var visual = new GameObject(config.name + "Preview", typeof(MeshFilter), typeof(MeshRenderer)).transform;
            visual.SetParent(rotation, false); visual.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = visual.GetComponent<MeshRenderer>(); renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            var q = Quaternion.Euler(60,0,0); var b = mesh.bounds; var fit = new Bounds(q*b.center, Vector3.zero);
            for (int i = 0; i < 8; i++) fit.Encapsulate(q*(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));
            float scale = 170 / Mathf.Max(fit.size.x, fit.size.y, fit.size.z);
            visual.localRotation = q; visual.localScale = Vector3.one*scale; visual.localPosition = -fit.center*scale;
            var so = new SerializedObject(root.GetComponent<MenuPartCreationView>()); var entries = so.FindProperty("entries");
            for (int i = 0; i < entries.arraySize; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("config").objectReferenceValue == config)
                    entry.FindPropertyRelative("previewTransform").objectReferenceValue = visual;
            }
            so.ApplyModifiedPropertiesWithoutUndo(); PrefabUtility.SaveAsPrefabAsset(root, MenuPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void BuildPanel()
    {
        var panel = UnityEngine.Object.FindFirstObjectByType<PartPanelUI>(FindObjectsInactive.Include);
        if (panel.GetComponent<BodyCustomizationView>() is BodyCustomizationView existing) { BodyAndFlightMenuLayoutSetup.ConfigureBody(existing); return; }
        var owner = Undo.AddComponent<BodyCustomizationView>(panel.gameObject);
        var panelObject = (GameObject)new SerializedObject(panel).FindProperty("panel").objectReferenceValue;
        var wrapper = Rect("BodyCustomization", panelObject.transform, new Vector2(19.2f,7.85f), new Vector2(.4f,-.1f));
        var content = Rect("Content", wrapper, new Vector2(19.2f,6.6f), Vector2.zero);
        content.gameObject.AddComponent<Image>().color = new Color(.025f,.045f,.06f,1);
        var title = Label(content, "Весь корпус • размер ±5%", new Vector2(9.6f,-.4f), new Vector2(18,.7f), .45f);
        UnityAction[] regionActions = { owner.Whole, owner.Nose, owner.Middle, owner.Tail };
        string[] names = { "Весь", "Нос", "Середина", "Хвост" };
        var regions = new Button[4];
        for (int i = 0; i < 4; i++) regions[i] = Button(content, names[i], new Vector2(2.4f+4.8f*i,-1.2f), new Vector2(4.5f,.95f), regionActions[i]);
        UnityAction[] modes = { owner.ScaleMode, owner.MoveMode, owner.RotateMode }; string[] labels = { "Размер", "Двигать", "Повернуть" };
        var modeButtons = new Button[3];
        for (int i = 0; i < 3; i++) modeButtons[i] = Button(content, labels[i], new Vector2(3.3f+6.3f*i,-2.3f), new Vector2(5.8f,.95f), modes[i]);
        var values = Label(content, "X 100% / Y 100% / Z 100%", new Vector2(9.6f,-3.15f), new Vector2(18,.65f), .42f);
        UnityAction[] minus = { owner.XMinus, owner.YMinus, owner.ZMinus }, plus = { owner.XPlus, owner.YPlus, owner.ZPlus };
        string[] axisNames = { "X • ширина", "Y • высота", "Z • длина" };
        for (int i = 0; i < 3; i++)
        {
            float y = -3.95f-i;
            Label(content, axisNames[i], new Vector2(3.3f,y), new Vector2(5.8f,.85f), .42f);
            Button(content, "−", new Vector2(9.6f,y), new Vector2(5.8f,.9f), minus[i]);
            Button(content, "+", new Vector2(15.9f,y), new Vector2(5.8f,.9f), plus[i]);
        }
        Button(wrapper, "Сброс режима", new Vector2(3.3f,-7.2f), new Vector2(5.8f,1.05f), owner.ResetCurrent);
        var handleButton = Button(wrapper, "Ручки: выкл.", new Vector2(9.6f,-7.2f), new Vector2(5.8f,1.05f), owner.ToggleGizmo);
        Button(wrapper, "Форма / Материал", new Vector2(15.9f,-7.2f), new Vector2(5.8f,1.05f), owner.ToggleProperties);
        var gizmo = new GameObject("BodyCustomizationGizmo").transform; Undo.RegisterCreatedObjectUndo(gizmo.gameObject,"Body customization gizmo");
        var handles = new BodyEditHandle[3]; var filters = new MeshFilter[3]; Mesh cubeMesh = null;
        for (int i = 0; i < 3; i++)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube); cube.name = "Body_" + "XYZ"[i];
            cube.transform.SetParent(gizmo, false); cube.transform.localScale = Vector3.one*.018f;
            cube.layer = AssetDatabase.LoadAssetAtPath<GameObject>(BodyPath).layer;
            filters[i] = cube.GetComponent<MeshFilter>(); cubeMesh = filters[i].sharedMesh;
            var renderer = cube.GetComponent<MeshRenderer>(); renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_GAME/Prefabs/NewParts/ArmCover/Handle_"+i+".mat");
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            cube.GetComponent<BoxCollider>().size = Vector3.one*2;
            handles[i] = cube.AddComponent<BodyEditHandle>(); handles[i].interactionLayers = 1;
            handles[i].colliders.Clear(); handles[i].colliders.Add(cube.GetComponent<BoxCollider>());
            var hs = new SerializedObject(handles[i]); hs.FindProperty("axis").intValue=i; hs.ApplyModifiedPropertiesWithoutUndo();
        }
        var data = new SerializedObject(owner);
        data.FindProperty("partPanel").objectReferenceValue=panel; data.FindProperty("controls").objectReferenceValue=wrapper.gameObject;
        data.FindProperty("content").objectReferenceValue=content.gameObject; data.FindProperty("title").objectReferenceValue=title;
        data.FindProperty("values").objectReferenceValue=values; data.FindProperty("handleLabel").objectReferenceValue=handleButton.GetComponentInChildren<TMP_Text>();
        data.FindProperty("gizmo").objectReferenceValue=gizmo;
        Assign(data,"handles",handles); Assign(data,"handleFilters",filters); Assign(data,"modeButtons",modeButtons); Assign(data,"regionButtons",regions);
        Assign(data,"handleMeshes",new Mesh[]{cubeMesh,ArmCoverCatalogSetup.GetArrowMesh(),RingMesh()});
        var standard = new SerializedObject(panel.GetComponent<ArmCoverAdjustmentView>()).FindProperty("standardSections");
        var sections = new List<GameObject>();
        for (int i = 0; i < standard.arraySize; i++)
            if (standard.GetArrayElementAtIndex(i).objectReferenceValue is GameObject section) sections.Add(section);
        Assign(data,"standardSections",sections.ToArray());
        data.ApplyModifiedProperties(); BodyAndFlightMenuLayoutSetup.ConfigureBody(owner); wrapper.gameObject.SetActive(false); gizmo.gameObject.SetActive(false);
    }

    private static Mesh RingMesh()
    {
        const string path="Assets/_GAME/Prefabs/NewParts/Bodies/BodyRotationRing.asset";
        var saved=AssetDatabase.LoadAssetAtPath<Mesh>(path); if(saved!=null)return saved;
        const int count=16; var v=new Vector3[count*4]; var tris=new List<int>();
        for(int i=0;i<count;i++)
        {
            float a=i*Mathf.PI*2/count; var p=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
            v[i]=p+Vector3.forward*.12f; v[count+i]=p*.65f+Vector3.forward*.12f;
            v[count*2+i]=p-Vector3.forward*.12f; v[count*3+i]=p*.65f-Vector3.forward*.12f;
        }
        void Quad(int a,int b,int c,int d){tris.AddRange(new[]{a,b,c,a,c,d});}
        for(int i=0;i<count;i++){int j=(i+1)%count;Quad(i,j,count+j,count+i);Quad(2*count+j,2*count+i,3*count+i,3*count+j);Quad(j,i,2*count+i,2*count+j);Quad(count+i,count+j,3*count+j,3*count+i);}
        var mesh=new Mesh{name="BodyRotationRing",vertices=v,triangles=tris.ToArray()};mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);return mesh;
    }
    private static void Assign<T>(SerializedObject data,string name,T[] values) where T:UnityEngine.Object
    {var a=data.FindProperty(name);a.arraySize=values.Length;for(int i=0;i<values.Length;i++)a.GetArrayElementAtIndex(i).objectReferenceValue=values[i];}
    private static RectTransform Rect(string name,Transform parent,Vector2 size,Vector2 position)
    {var go=new GameObject(name,typeof(RectTransform));go.layer=5;var r=(RectTransform)go.transform;r.SetParent(parent,false);r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);r.sizeDelta=size;r.anchoredPosition=position;return r;}
    private static TMP_Text Label(Transform parent,string text,Vector2 position,Vector2 size,float fontSize)
    {var r=Rect(text,parent,size,position);r.pivot=new Vector2(.5f,.5f);var label=r.gameObject.AddComponent<TextMeshProUGUI>();label.font=Font;label.text=text;label.fontSize=fontSize;label.alignment=TextAlignmentOptions.Center;label.color=Color.white;label.raycastTarget=false;return label;}
    private static Button Button(Transform parent,string text,Vector2 position,Vector2 size,UnityAction action)
    {var r=Rect(text,parent,size,position);r.pivot=new Vector2(.5f,.5f);var image=r.gameObject.AddComponent<Image>();image.color=new Color(.08f,.16f,.2f,1);var b=r.gameObject.AddComponent<Button>();b.targetGraphic=image;b.navigation=new Navigation{mode=Navigation.Mode.None};UnityEventTools.AddPersistentListener(b.onClick,action);var label=Label(r,text,new Vector2(size.x/2,-size.y/2),size*.95f,.42f);return b;}
}
#endif


