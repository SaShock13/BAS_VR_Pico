using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class DroneTransferFlight : MonoBehaviour
{
    internal const string EngineClipId = "DroneTransferEngine";
    private readonly List<Transform> _rotors = new();
    private Dictionary<Mesh, Mesh> _meshSnapshots;
    private AudioSource _engine;

    internal static bool Play(Clean_AssemblySystem assembly, string droneId, AudioClip engineClip)
    {
        var source = assembly.GetViewById(droneId);
        if (source == null) return false;

        GameObject presentation = null;
        try
        {
            presentation = new GameObject("Drone Transfer Flight");
            SceneManager.MoveGameObjectToScene(presentation, source.gameObject.scene);
            presentation.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            var flight = presentation.AddComponent<DroneTransferFlight>();
            if (!flight.CopyAppearance(source, assembly))
            {
                Destroy(presentation);
                return false;
            }

            if (engineClip != null)
            {
                var engine = presentation.AddComponent<AudioSource>();
                engine.playOnAwake = false;
                engine.clip = engineClip;
                engine.loop = true;
                engine.spatialBlend = 1f;
                engine.minDistance = 1f;
                engine.maxDistance = 12f;
                engine.dopplerLevel = 0f;
                flight._engine = engine;
            }

            flight.StartCoroutine(flight.Depart(Camera.main));
            return true;
        }
        catch (Exception exception)
        {
            if (presentation != null) Destroy(presentation);
            Debug.LogException(exception);
            return false;
        }
    }

    internal bool CopyAppearance(DronePartView source, Clean_AssemblySystem assembly)
    {
        var rotorHubs = new Dictionary<DronePartView, Transform>();
        var properties = new MaterialPropertyBlock();
        bool copied = false;
        foreach (var renderer in source.GetComponentsInChildren<MeshRenderer>())
        {
            if (!renderer.enabled || renderer.forceRenderingOff ||
                !renderer.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) continue;

            var parent = transform;
            var part = renderer.GetComponentInParent<DronePartView>();
            if (part != null && assembly.GetPartDomainState(part.InstanceId)?.Type == PartType.Propeller)
            {
                if (!rotorHubs.TryGetValue(part, out parent))
                {
                    parent = new GameObject("Rotor Hub").transform;
                    parent.SetParent(transform, false);
                    parent.SetPositionAndRotation(part.transform.position, part.transform.rotation);
                    rotorHubs.Add(part, parent);
                    _rotors.Add(parent);
                }
            }

            var visual = new GameObject(renderer.name);
            visual.layer = renderer.gameObject.layer;
            visual.transform.SetParent(parent, false);
            visual.transform.SetPositionAndRotation(renderer.transform.position, renderer.transform.rotation);
            visual.transform.localScale = renderer.transform.lossyScale;
            visual.AddComponent<MeshFilter>().sharedMesh = CaptureMesh(filter.sharedMesh, part);
            var copy = visual.AddComponent<MeshRenderer>();
            var materials = renderer.sharedMaterials;
            copy.sharedMaterials = materials;
            copy.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            copy.receiveShadows = renderer.receiveShadows;
            copy.renderingLayerMask = renderer.renderingLayerMask;
            part?.SuspendGeometryErrorTint();
            renderer.GetPropertyBlock(properties);
            copy.SetPropertyBlock(properties);
            for (int i = 0; i < materials.Length; i++)
            {
                renderer.GetPropertyBlock(properties, i);
                if (!properties.isEmpty) copy.SetPropertyBlock(properties, i);
            }
            part?.RegisterGeometryPreview(copy);
            part?.ResumeGeometryErrorTint();
            copied = true;
        }
        return copied;
    }

    private Mesh CaptureMesh(Mesh mesh, DronePartView part)
    {
        if (part == null || !part.TryGetComponent<CustomizableBody>(out var body) || !body.OwnsRuntimeMesh(mesh))
            return mesh;

        // The transfer presentation can outlive the part that owns the deformed mesh.
        _meshSnapshots ??= new Dictionary<Mesh, Mesh>();
        if (!_meshSnapshots.TryGetValue(mesh, out var snapshot))
        {
            snapshot = Instantiate(mesh);
            _meshSnapshots.Add(mesh, snapshot);
        }
        return snapshot;
    }

    private void OnDestroy()
    {
        if (_meshSnapshots == null) return;
        foreach (var mesh in _meshSnapshots.Values)
        {
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
        }
    }

    private IEnumerator Depart(Camera camera)
    {
        const float spoolTime = 0.4f;
        const float climbTime = 0.65f;
        const float travelTime = 1.65f;
        var start = transform.position;
        var rotation = transform.rotation;
        var head = camera != null ? camera.transform.position : start;
        var forward = Vector3.ProjectOnPlane(camera != null ? camera.transform.forward : transform.forward, Vector3.up);
        forward = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
        var side = Vector3.Cross(Vector3.up, forward);
        if (Vector3.Dot(start - head, side) < 0f) side = -side;
        var top = new Vector3(start.x, Mathf.Max(start.y + 0.75f, head.y + 0.5f), start.z);
        var end = head - forward * 5f + side * 0.8f;
        end.y = top.y + 0.65f;
        var middle = (top + end) * 0.5f + side * 3f + Vector3.up * 0.7f;

        if (_engine != null)
        {
            _engine.volume = 0f;
            _engine.pitch = 0.75f;
            _engine.Play();
        }

        const float duration = spoolTime + climbTime + travelTime;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            float spin = Mathf.Clamp01(elapsed / spoolTime);
            float climb = Mathf.Clamp01((elapsed - spoolTime) / climbTime);
            float travel = Mathf.Clamp01((elapsed - spoolTime - climbTime) / travelTime);
            float t = Mathf.SmoothStep(0f, 1f, travel);
            transform.position = travel > 0f
                ? Vector3.Lerp(Vector3.Lerp(top, middle, t), Vector3.Lerp(middle, end, t), t)
                : Vector3.Lerp(start, top, Mathf.SmoothStep(0f, 1f, climb));
            transform.rotation = rotation * Quaternion.Euler(12f * Mathf.Sin(travel * Mathf.PI), 0f, 0f);
            float angle = 3000f * spin * Time.unscaledDeltaTime;
            for (int i = 0; i < _rotors.Count; i++)
                _rotors[i].Rotate(Vector3.up, (i % 2 == 0 ? angle : -angle), Space.Self);
            var fade = 1f - Mathf.InverseLerp(0.75f, 1f, travel);
            transform.localScale = Vector3.one * Mathf.Lerp(0.1f, 1f, fade);
            if (_engine != null)
            {
                _engine.pitch = Mathf.Lerp(0.75f, 1.25f, spin);
                _engine.volume = 0.6f * spin * fade;
            }
            yield return null;
        }
        Destroy(gameObject);
    }
}
