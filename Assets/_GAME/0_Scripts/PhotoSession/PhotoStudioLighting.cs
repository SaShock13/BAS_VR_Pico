using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Small, static studio environment. No probe cameras, realtime reflections or frame callbacks.
public sealed class PhotoStudioLighting : IDisposable
{
    private readonly Scene _scene;
    private readonly AmbientMode _ambientMode;
    private readonly Color _ambientLight;
    private readonly float _ambientIntensity, _reflectionIntensity;
    private readonly SphericalHarmonicsL2 _probe;
    private readonly DefaultReflectionMode _reflectionMode;
    private readonly Texture _reflection;
    private readonly Cubemap _studioReflection;

    public PhotoStudioLighting()
    {
        _scene = SceneManager.GetActiveScene();
        _ambientMode = RenderSettings.ambientMode;
        _ambientLight = RenderSettings.ambientLight;
        _ambientIntensity = RenderSettings.ambientIntensity;
        _probe = RenderSettings.ambientProbe;
        _reflectionMode = RenderSettings.defaultReflectionMode;
        _reflection = RenderSettings.customReflectionTexture;
        _reflectionIntensity = RenderSettings.reflectionIntensity;

        var fill = new Color(.08f, .08f, .08f, 1);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = fill;
        RenderSettings.ambientIntensity = 1;
        var probe = new SphericalHarmonicsL2();
        probe.AddAmbientLight(fill);
        RenderSettings.ambientProbe = probe;
        _studioReflection = new Cubemap(16, TextureFormat.RGBA32, true) { name = "Photo studio static reflection" };
        var pixels = new Color[16 * 16];
        float[] levels = { .22f, .22f, .4f, .06f, .12f, .32f };
        for (int face = 0; face < 6; face++)
        {
            var color = new Color(levels[face], levels[face], levels[face], 1);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = color;
            _studioReflection.SetPixels(pixels, (CubemapFace)face);
        }
        _studioReflection.Apply(true, true);
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.customReflectionTexture = _studioReflection;
        RenderSettings.reflectionIntensity = .65f;
    }

    public void Dispose()
    {
        // A Single scene transition may already have activated the destination's lighting.
        if (SceneManager.GetActiveScene() == _scene)
        {
            RenderSettings.ambientMode = _ambientMode;
            RenderSettings.ambientLight = _ambientLight;
            RenderSettings.ambientIntensity = _ambientIntensity;
            RenderSettings.ambientProbe = _probe;
            RenderSettings.defaultReflectionMode = _reflectionMode;
            RenderSettings.customReflectionTexture = _reflection;
            RenderSettings.reflectionIntensity = _reflectionIntensity;
        }
        PhotoCapture.Release(_studioReflection);
    }
}
