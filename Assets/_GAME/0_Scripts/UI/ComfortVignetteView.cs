using UnityEngine;
using UnityEngine.UI;
using Zenject;

// Samples the rig, never the tracked head: leaning and looking around stay unrestricted.
[DefaultExecutionOrder(10000)]
public sealed class ComfortVignetteView : MonoBehaviour
{
    [SerializeField] private Transform rig;
    [SerializeField] private Camera head;
    [SerializeField] private Canvas canvas;
    [SerializeField] private CanvasGroup opacity;
    [SerializeField] private ComfortVignetteImage image;
    private IComfortSettings settings;
    private Material material;
    private Vector3 previousPosition;
    private float previousYaw, snapUntil, alpha, projectionCheck;
    private bool sampled;
    private static readonly int Coverage = Shader.PropertyToID("_Coverage");

    [Inject]
    public void Construct(IComfortSettings value)
    {
        settings = value;
        settings.Changed += Refresh;
    }

    private void Start()
    {
        material = new Material(image.material);
        image.material = material;
        opacity.blocksRaycasts = opacity.interactable = false;
        image.raycastTarget = false;
        Refresh();
        FitCanvas();
    }

    private void Refresh()
    {
        if (settings == null) return;
        float coverage = Mathf.Lerp(.1f, .5f, settings.VignetteStrength);
        if (material) material.SetFloat(Coverage, coverage);
        image.SetCoverage(coverage);
        sampled = false;
        snapUntil = 0;
        if (!settings.Vignette)
        {
            alpha = 0;
            opacity.alpha = 0;
            canvas.enabled = false;
        }
        enabled = settings.Vignette;
    }

    private void LateUpdate()
    {
        if (settings == null || !head || !head.isActiveAndEnabled) { Hide(); return; }
        float dt = Time.unscaledDeltaTime;
        var position = rig.position;
        float yaw = rig.eulerAngles.y;
        bool moving = false, turning = false;
        if (sampled && dt > 0)
        {
            var delta = position - previousPosition;
            delta.y = 0;
            // Exclude teleport jumps and gravity. Actual displacement also avoids darkening against walls.
            moving = !settings.Teleport && delta.sqrMagnitude > .0004f * dt * dt && delta.sqrMagnitude < .25f;
            float angle = Mathf.Abs(Mathf.DeltaAngle(previousYaw, yaw));
            turning = angle > dt;
            // An instantaneous snap needs a short envelope to make a gradual fade visible.
            if (!settings.SmoothTurn && angle > 5) snapUntil = Time.unscaledTime + settings.VignetteFadeTime;
        }
        previousPosition = position;
        previousYaw = yaw;
        sampled = true;
        float target = moving || turning || Time.unscaledTime < snapUntil ? 1 : 0;
        alpha = Mathf.MoveTowards(alpha, target, dt / settings.VignetteFadeTime);
        opacity.alpha = Mathf.SmoothStep(0, 1, alpha);
        canvas.enabled = alpha > 0;
        // XR projection becomes available after startup; no queries or allocations per eye each frame.
        if (Time.unscaledTime >= projectionCheck)
        {
            FitCanvas();
            projectionCheck = Time.unscaledTime + 1;
        }
    }

    private void FitCanvas()
    {
        float distance = Mathf.Max(.5f, head.nearClipPlane + .05f);
        float horizontal = Mathf.Tan(head.fieldOfView * Mathf.Deg2Rad * .5f) * head.aspect;
        float vertical = Mathf.Tan(head.fieldOfView * Mathf.Deg2Rad * .5f);
        if (head.stereoEnabled)
        {
            EyeBounds(head.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left), ref horizontal, ref vertical);
            EyeBounds(head.GetStereoProjectionMatrix(Camera.StereoscopicEye.Right), ref horizontal, ref vertical);
        }
        var rect = (RectTransform)canvas.transform;
        rect.localPosition = new Vector3(0, 0, distance);
        rect.sizeDelta = new Vector2(2 * (horizontal * distance + .06f), 2 * vertical * distance) * 1.05f;
    }

    private static void EyeBounds(Matrix4x4 projection, ref float horizontal, ref float vertical)
    {
        horizontal = Mathf.Max(horizontal, (1 + Mathf.Abs(projection.m02)) / Mathf.Abs(projection.m00));
        vertical = Mathf.Max(vertical, (1 + Mathf.Abs(projection.m12)) / Mathf.Abs(projection.m11));
    }

    private void Hide()
    {
        alpha = 0;
        snapUntil = 0;
        sampled = false;
        if (opacity) opacity.alpha = 0;
        if (canvas) canvas.enabled = false;
    }

    private void OnDisable() => Hide();
    private void OnDestroy()
    {
        if (settings != null) settings.Changed -= Refresh;
        if (material) Destroy(material);
    }
}
