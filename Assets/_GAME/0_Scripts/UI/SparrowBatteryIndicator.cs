using UnityEngine;
using UnityEngine.XR;

[RequireComponent(typeof(Renderer))]
public sealed class SparrowBatteryIndicator : MonoBehaviour
{
    [SerializeField] private XRNode hand = XRNode.LeftHand;
    [SerializeField] private Texture[] levels;
    private static readonly int MainTexture = Shader.PropertyToID("_MainTex");
    private static readonly int EmissionTexture = Shader.PropertyToID("_EmissionMap");
    private Renderer display;
    private MaterialPropertyBlock properties;
    private int shown = -2;
    private float nextPoll;

    private void OnEnable()
    {
        display = GetComponent<Renderer>();
        properties ??= new MaterialPropertyBlock();
        shown = -2;
        Refresh();
    }

    private void Update()
    {
        if (Time.unscaledTime >= nextPoll) Refresh();
    }

    private void Refresh()
    {
        nextPoll = Time.unscaledTime + 10f;
        var controller = InputDevices.GetDeviceAtXRNode(hand);
        var loader = UnityEngine.XR.Management.XRGeneralSettings.Instance?.Manager?.activeLoader;
        bool picoIntegration = loader is Unity.XR.PXR.PXR_Loader;
        int level = controller.isValid && controller.TryGetFeatureValue(CommonUsages.batteryLevel, out float value)
            ? ResolveLevel(value, picoIntegration) : -1;
        Display(level);
    }

    private void Display(int level)
    {
        if (shown == level) return;
        shown = level;
        display.enabled = levels != null && level >= 0 && level < levels.Length && levels[level];
        if (!display.enabled) return;
        display.GetPropertyBlock(properties);
        properties.SetTexture(MainTexture, levels[level]);
        properties.SetTexture(EmissionTexture, levels[level]);
        display.SetPropertyBlock(properties);
    }

    // PICO Integration supplies discrete values 1–5. OpenXR uses a normalized value.
    public static int ResolveLevel(float value, bool picoIntegration)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f || value > 5f) return -1;
        if (value > 1f || (picoIntegration && value == 1f))
            return Mathf.Clamp(Mathf.RoundToInt(value) - 1, 0, 4);
        return Mathf.Clamp(Mathf.CeilToInt(value * 5f) - 1, 0, 4);
    }
}

