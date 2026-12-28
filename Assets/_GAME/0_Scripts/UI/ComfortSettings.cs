using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;

public enum ComfortOption { Teleport, WalkSpeed, SmoothTurn, TurnSpeed, SnapAngle, Vignette, VignetteFadeTime, VignetteStrength }

public sealed class SetComfortRequest : IAppEvent
{
    public string EventId => nameof(SetComfortRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public ComfortOption Option;
    public float Value;
}

public interface IComfortSettings
{
    bool Teleport { get; }
    bool SmoothTurn { get; }
    float WalkSpeed { get; }
    float TurnSpeed { get; }
    float SnapAngle { get; }
    bool Vignette { get; }
    float VignetteFadeTime { get; }
    float VignetteStrength { get; }
    event Action Changed;
}

// Preferences are shared across scenes; providers are owned by their scene's rig.
public sealed class ComfortSettings : IComfortSettings, IInitializable, IDisposable
{
    private const string Prefix = "Comfort.";
    private readonly IEventBus bus;
    private readonly Scene scene;
    private IDisposable subscription;
    public bool Teleport { get; private set; }
    public bool SmoothTurn { get; private set; }
    public float WalkSpeed { get; private set; }
    public float TurnSpeed { get; private set; }
    public float SnapAngle { get; private set; }
    public bool Vignette { get; private set; }
    public float VignetteFadeTime { get; private set; }
    public float VignetteStrength { get; private set; }
    public event Action Changed;

    public ComfortSettings(IEventBus bus, Scene scene) { this.bus = bus; this.scene = scene; }

    public void Initialize()
    {
        Teleport = PlayerPrefs.GetInt(Prefix + ComfortOption.Teleport, 0) != 0;
        SmoothTurn = PlayerPrefs.GetInt(Prefix + ComfortOption.SmoothTurn, 0) != 0;
        WalkSpeed = Clamp(PlayerPrefs.GetFloat(Prefix + ComfortOption.WalkSpeed, 1.5f), .5f, 4, 1.5f);
        TurnSpeed = Clamp(PlayerPrefs.GetFloat(Prefix + ComfortOption.TurnSpeed, 60), 15, 120, 60);
        SnapAngle = Angle(PlayerPrefs.GetFloat(Prefix + ComfortOption.SnapAngle, 30));
        Vignette = PlayerPrefs.GetInt(Prefix + ComfortOption.Vignette, 1) != 0;
        VignetteFadeTime = Clamp(PlayerPrefs.GetFloat(Prefix + ComfortOption.VignetteFadeTime, .5f), .1f, 2, .5f);
        VignetteStrength = Clamp(PlayerPrefs.GetFloat(Prefix + ComfortOption.VignetteStrength, 0), 0, 1, 0);
        subscription = bus.Subscribe<SetComfortRequest>(Set);
    }

    public static float Clamp(float value, float min, float max, float fallback) =>
        float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, min, max);
    public static float Angle(float value) => 15 * Mathf.Round(Clamp(value, 15, 45, 30) / 15);

    private void Set(SetComfortRequest request)
    {
        float value;
        switch (request.Option)
        {
            case ComfortOption.Teleport: Teleport = request.Value > .5f; value = Teleport ? 1 : 0; break;
            case ComfortOption.SmoothTurn: SmoothTurn = request.Value > .5f; value = SmoothTurn ? 1 : 0; break;
            case ComfortOption.WalkSpeed: value = WalkSpeed = Clamp(request.Value, .5f, 4, 1.5f); break;
            case ComfortOption.TurnSpeed: value = TurnSpeed = Clamp(request.Value, 15, 120, 60); break;
            case ComfortOption.SnapAngle: value = SnapAngle = Angle(request.Value); break;
            case ComfortOption.Vignette: Vignette = request.Value > .5f; value = Vignette ? 1 : 0; break;
            case ComfortOption.VignetteFadeTime: value = VignetteFadeTime = Clamp(request.Value, .1f, 2, .5f); break;
            case ComfortOption.VignetteStrength: value = VignetteStrength = Clamp(request.Value, 0, 1, 0); break;
            default: return;
        }
        if (request.Option == ComfortOption.Teleport || request.Option == ComfortOption.SmoothTurn || request.Option == ComfortOption.Vignette)
            PlayerPrefs.SetInt(Prefix + request.Option, (int)value);
        else PlayerPrefs.SetFloat(Prefix + request.Option, value);
        Changed?.Invoke();
    }

    public void Dispose() { subscription?.Dispose(); Changed = null; PlayerPrefs.Save(); }
}
