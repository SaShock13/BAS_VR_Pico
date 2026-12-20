using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class AssemblyPanelAnchor : MonoBehaviour
{
#if UNITY_EDITOR
    [Serializable]
    private struct PanelPreview
    {
        public string label;
        public Mesh mesh;
        public Matrix4x4 meshFromAnchor;
        public Vector3 labelPosition;
        public Color color;
    }

    [SerializeField, HideInInspector] private PanelPreview[] previews;

    internal void SetPreview(MovablePanelView part, MovablePanelView drone, Vector3 center)
    {
        previews = new[]
        {
            Capture(part, center, "Панель детали", Color.cyan),
            Capture(drone, center, "Панель дрона", Color.yellow)
        };
    }

    private static PanelPreview Capture(MovablePanelView panel, Vector3 center, string label, Color color)
    {
        var surface = panel.transform.Find("Surface");
        var filter = surface != null ? surface.GetComponent<MeshFilter>() : null;
        return new PanelPreview
        {
            label = label,
            mesh = filter != null ? filter.sharedMesh : null,
            meshFromAnchor = filter != null ? Matrix4x4.Translate(-center) * surface.localToWorldMatrix : Matrix4x4.identity,
            labelPosition = panel.transform.position - center,
            color = color
        };
    }

    private void OnDrawGizmosSelected()
    {
        if (previews == null) return;
        var oldMatrix = Gizmos.matrix;
        var oldColor = Gizmos.color;
        var pose = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
        foreach (var panel in previews)
        {
            Gizmos.color = panel.color;
            Gizmos.matrix = pose * panel.meshFromAnchor;
            if (panel.mesh != null) Gizmos.DrawWireMesh(panel.mesh);
            var position = pose.MultiplyPoint3x4(panel.labelPosition);
            UnityEditor.Handles.Label(position, panel.label);
            Gizmos.matrix = Matrix4x4.identity;
            Gizmos.DrawLine(position, position - transform.forward * 0.18f);
        }
        Gizmos.matrix = oldMatrix;
        Gizmos.color = oldColor;
    }
#endif

    internal static List<MovablePanelView> GetInspectorPanels(Scene core, out MovablePanelView part, out MovablePanelView drone)
    {
        part = null;
        drone = null;
        var panels = new List<MovablePanelView>();
        foreach (var root in core.GetRootGameObjects())
        {
            foreach (var panel in root.GetComponentsInChildren<MovablePanelView>(true))
            {
                if (panel.name == "Curved Part Screen") part = panel;
                bool isDrone = panel.name.StartsWith("Curved Drone Screen", StringComparison.Ordinal);
                if (isDrone && (drone == null || panel.gameObject.activeSelf))
                    drone = panel;
                if (panel.name == "Curved Part Screen" || isDrone)
                    panels.Add(panel);
            }
        }
        return panels;
    }

    internal static Vector3 GetPairCenter(MovablePanelView part, MovablePanelView drone) =>
        (part.transform.position + drone.transform.position) * 0.5f;

    internal void PlacePanels(Scene core)
    {
        var panels = GetInspectorPanels(core, out var part, out var drone);
        if (part == null || drone == null)
        {
            Debug.LogWarning("Assembly panel anchor could not locate the inspector pair in Core.", this);
            return;
        }

        var center = GetPairCenter(part, drone);
        foreach (var panel in panels)
        {
            var current = panel.transform;
            panel.SetHomePose(transform.position + transform.rotation * (current.position - center),
                transform.rotation * current.rotation);
        }
    }
}
