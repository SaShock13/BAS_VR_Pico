using System.Collections.Generic;
using UnityEngine;

// One presenter for the whole drone; driven by the existing flight LateUpdate.
public sealed class FlightMotorEffects
{
    private readonly List<Transform> _visuals = new();
    private readonly List<Transform> _hubs = new();
    private readonly DroneDebugInput _input;
    private readonly AudioSource _sound;
    private float _rundownThrottle;
    private bool _fadingOut, _fadePaused;
    private float _fadeDuration, _fadeElapsed, _fadeVolume, _fadePitch, _fadeSpin, _lastSpin;

    public FlightMotorEffects(Transform drone, DroneDebugInput input, AudioClip clip,
        IReadOnlyList<DronePartView> propellers)
    {
        _input = input;
        _sound = drone.gameObject.AddComponent<AudioSource>();
        _sound.playOnAwake = false;
        _sound.loop = true;
        _sound.clip = clip;
        _sound.spatialBlend = 1f;
        _sound.panStereo = 0f;
        _sound.minDistance = 1.5f;
        _sound.maxDistance = 80f;
        _sound.rolloffMode = AudioRolloffMode.Logarithmic;
        _sound.dopplerLevel = 0f;
        _sound.volume = 0.65f;
        foreach (var propeller in propellers)
        {
            // Rotate visual branches only; socket roots and physical colliders stay fixed.
            foreach (var renderer in propeller.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer.enabled) continue;
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                // Some legacy meshes carry their colliders on the renderer itself.
                // Copy only rendering, keeping all original physics transforms stationary.
                var visual = new GameObject("Flight Rotor Visual").transform;
                visual.gameObject.layer = renderer.gameObject.layer;
                visual.SetParent(renderer.transform, false);
                visual.gameObject.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var copy = visual.gameObject.AddComponent<MeshRenderer>();
                copy.sharedMaterials = renderer.sharedMaterials;
                copy.shadowCastingMode = renderer.shadowCastingMode;
                copy.receiveShadows = renderer.receiveShadows;
                copy.renderingLayerMask = renderer.renderingLayerMask;
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                copy.SetPropertyBlock(block);
                for (int slot = 0; slot < copy.sharedMaterials.Length; slot++)
                {
                    renderer.GetPropertyBlock(block, slot);
                    copy.SetPropertyBlock(block, slot);
                }
                renderer.enabled = false;
                _visuals.Add(visual);
                _hubs.Add(propeller.transform);
            }
        }
    }

    public void SetFirstPerson(bool firstPerson)
    {
        // FPV engine sound is centered in the head; external views locate it on the drone.
        if (_sound == null) return;
        _sound.panStereo = 0f;
        _sound.spatialBlend = firstPerson ? 0f : 1f;
    }

    public void BeginRundown() => _rundownThrottle = Mathf.Clamp01(_input.CurrentInput.Throttle);

    public void Refresh(float? residualPower = null)
    {
        if (_sound == null) return;
        if (_fadingOut)
        {
            if (Time.timeScale <= 0f)
            {
                if (_sound.isPlaying) _sound.Pause();
                _fadePaused = true;
                return;
            }
            if (_fadePaused) { _sound.UnPause(); _fadePaused = false; }
            _fadeElapsed += Time.deltaTime;
            float remaining = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_fadeElapsed / _fadeDuration));
            _sound.volume = _fadeVolume * remaining;
            float flutter = Mathf.Sin(_fadeElapsed * 24f) * .035f * remaining * (1f - remaining);
            _sound.pitch = Mathf.Lerp(.35f, _fadePitch, remaining) + flutter;
            RotateVisuals(_fadeSpin * remaining);
            if (_fadeElapsed >= _fadeDuration) Stop();
            return;
        }
        bool running = Time.timeScale > 0f &&
            (residualPower.HasValue ? residualPower.Value > 0f : _input.isActiveAndEnabled && _input.MotorsRunning);
        if (!running)
        {
            if (_sound.isPlaying) _sound.Stop();
            return;
        }
        if (!_sound.isPlaying && _sound.clip != null) _sound.Play();
        _sound.volume = .65f;
        float throttle = residualPower.HasValue
            ? _rundownThrottle * residualPower.Value
            : Mathf.Clamp01(_input.CurrentInput.Throttle);
        _sound.pitch = Mathf.Lerp(0.8f, 1.5f, throttle);
        float spin = residualPower.HasValue
            ? Mathf.Lerp(720f, 3600f, _rundownThrottle) * residualPower.Value
            : Mathf.Lerp(720f, 3600f, throttle);
        _lastSpin = spin;
        RotateVisuals(spin);
    }

    private void RotateVisuals(float spin)
    {
        float angle = spin * Time.deltaTime;
        for (int i = 0; i < _visuals.Count; i++)
            if (_visuals[i] != null && _hubs[i] != null)
                _visuals[i].RotateAround(_hubs[i].position, _hubs[i].up, angle);
    }

    public void Stop()
    {
        _fadingOut = _fadePaused = false;
        if (_sound != null) _sound.Stop();
    }

    public void FadeOut(float duration)
    {
        if (_sound == null || !_sound.isPlaying || duration <= 0f) { Stop(); return; }
        _fadingOut = true;
        _fadePaused = false;
        _fadeElapsed = 0f;
        _fadeDuration = duration;
        _fadeVolume = _sound.volume;
        _fadePitch = _sound.pitch;
        _fadeSpin = _lastSpin;
    }
}
