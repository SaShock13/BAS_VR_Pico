#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;

public static class CurvedDropdownVerification
{
    [MenuItem("Tools/BAS VR/Verify/Material and preset single click")]
    public static void Run()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Edit Mode only.");
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var root = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_GAME/Prefabs/UI/Curved Part Screen.prefab"), scene);
            var es = new GameObject("Test ES", typeof(EventSystem));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(es, scene);
            var dropdowns = root.GetComponentsInChildren<CurvedScreenDropdown>(true);
            if (dropdowns.Length != 2) throw new Exception("Material/preset dropdown migration missing.");
            foreach (var dropdown in dropdowns)
            {
                for (var node = dropdown.transform; node != null; node = node.parent) node.gameObject.SetActive(true);
                typeof(CurvedScreenDropdown).GetMethod("OnEnable", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(dropdown, null);
                // TMP initializes its tween runner only in Play Mode. Supply it for this Edit Mode fixture.
                var field = typeof(TMP_Dropdown).GetField("m_AlphaTweenRunner", BindingFlags.NonPublic | BindingFlags.Instance);
                var runner = Activator.CreateInstance(field.FieldType, true);
                runner.GetType().GetMethod("Init").Invoke(runner, new object[] { dropdown });
                field.SetValue(dropdown, runner);
                dropdown.alphaFadeSpeed = 0;
                dropdown.ClearOptions();
                dropdown.AddOptions(new List<string> { "first", "second", "third" });
                dropdown.SetValueWithoutNotify(0);
                int applied = 0;
                dropdown.onValueChanged.AddListener(_ => applied++);
                foreach (int index in new[] { 1, 1, 2, 2, 0 })
                {
                    int before = applied;
                    dropdown.Show();
                    var choice = dropdown.transform.Find("Dropdown List")
                        .GetComponentsInChildren<CurvedDropdownChoice>(true)
                        .First(c => c.transform.GetSiblingIndex() - 1 == index);
                    var pointer = new PointerEventData(es.GetComponent<EventSystem>())
                        { button = PointerEventData.InputButton.Left };
                    ExecuteEvents.Execute(choice.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                    ExecuteEvents.Execute(choice.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                    if (dropdown.value != index || applied != before + 1)
                        throw new Exception($"{dropdown.name}: option {index}, apply events: {applied - before}");
                }
            }
            Debug.Log("PASS: material/preset dropdowns apply once per click, including repeated selections.");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
#endif

