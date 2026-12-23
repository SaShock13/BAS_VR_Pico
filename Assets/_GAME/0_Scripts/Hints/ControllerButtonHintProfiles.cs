using System;
using UnityEngine;

// Meshes are extracted in the Editor; no mesh reads or baking on the headset.
public sealed class ControllerButtonHintProfiles : ScriptableObject
{
    [Serializable]
    public struct Surface
    {
        public Mesh Source;
        public string Bone;
        public Mesh Mesh;
    }
    public Surface[] Surfaces;

    public bool TryGet(Mesh source, string bone, out Mesh mesh)
    {
        if (Surfaces != null)
            foreach (var surface in Surfaces)
                if (surface.Source == source && surface.Bone == bone)
                { mesh = surface.Mesh; return mesh != null; }
        mesh = null;
        return false;
    }
}
