using System;
using UnityEngine;

public sealed class PlateStandoffMount : MonoBehaviour
{
    [Serializable]
    private sealed class Layout
    {
        public Mesh upperPlateMesh;
        public Vector3[] lowerContacts;
        public Vector3[] upperContacts;
    }

    [SerializeField] private Mesh standoffMesh;
    [SerializeField] private Material blueMaterial;
    [SerializeField] private float diameter = 0.003f;
    [SerializeField] private Layout[] layouts;

    internal GameObject CreateFor(DronePartView upperPlate)
    {
        var upperFilter = upperPlate.GetComponentInChildren<MeshFilter>(true);
        if (upperFilter == null || standoffMesh == null || blueMaterial == null || layouts == null) return null;

        foreach (var layout in layouts)
        {
            if (layout.upperPlateMesh != upperFilter.sharedMesh ||
                layout.lowerContacts.Length != 4 || layout.upperContacts.Length != 4) continue;

            var group = new GameObject("Plate Standoffs");
            group.transform.SetParent(upperPlate.transform, false);
            for (int i = 0; i < 4; i++)
            {
                var lower = group.transform.InverseTransformPoint(transform.TransformPoint(layout.lowerContacts[i]));
                var upper = layout.upperContacts[i];
                var axis = upper - lower;
                var post = new GameObject("Standoff");
                post.layer = upperFilter.gameObject.layer;
                post.transform.SetParent(group.transform, false);
                post.transform.SetLocalPositionAndRotation((lower + upper) * 0.5f,
                    Quaternion.FromToRotation(Vector3.up, axis));
                post.transform.localScale = new Vector3(diameter, axis.magnitude / standoffMesh.bounds.size.y, diameter);
                post.AddComponent<MeshFilter>().sharedMesh = standoffMesh;
                var renderer = post.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = blueMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return group;
        }
        return null;
    }
}
