using UnityEngine;
using UnityEngine.SceneManagement;

public class Cargo : MonoBehaviour
{
    [SerializeField, Min(.01f)] private float breakingImpulse = .55f;
    [SerializeField] private GameObject brokenVisual;
    public bool IsBroken { get; private set; }
    public Vector3 LastReleasePosition { get; private set; }
    public event System.Action<Cargo> Broken;
    public Rigidbody Body { get; private set; }
    public bool IsAttached { get; private set; }
    public bool WasPickedUp { get; private set; }
    public bool IsDelivered { get; private set; }
    private Collider[] _captureShapes;
    private Renderer _intactRenderer;
    private PhysicsScene _physicsScene;
    private float _lastSupportTime = float.NegativeInfinity;
    public bool HasSupport => Time.time - _lastSupportTime <= Time.fixedDeltaTime * 2f ||
        (_lastSupportTime > float.NegativeInfinity && Body != null && Body.IsSleeping());
    public bool CanAttach => isActiveAndEnabled && !IsBroken && !IsAttached && !IsDelivered && Body != null && !Body.isKinematic;
    public bool CanRemainAttached => isActiveAndEnabled && !IsBroken && IsAttached && !IsDelivered && Body != null && !Body.isKinematic;

    private void Awake()
    {
        Body = GetComponent<Rigidbody>();
        _intactRenderer = GetComponent<Renderer>();
        _captureShapes = GetComponentsInChildren<Collider>();
        _physicsScene = gameObject.scene.GetPhysicsScene();
    }

    // Test the actual tip and its travel since the previous physics step. This also
    // catches a sleeping cube and a fast pass without relying on trigger delivery.
    public bool TouchesHook(Vector3 previous, Vector3 tip, float radius)
    {
        var travel = tip - previous;
        float distance = travel.magnitude;
        float radiusSquared = radius * radius;
        var sweptBounds = new Bounds(previous, Vector3.zero);
        sweptBounds.Encapsulate(tip);
        sweptBounds.Expand(radius * 2f);
        int sweepLayers = 0;
        for (int i = 0; i < _captureShapes.Length; i++)
        {
            var shape = _captureShapes[i];
            if (shape == null || !shape.enabled || shape.isTrigger || !shape.gameObject.activeInHierarchy) continue;
            if (!shape.bounds.Intersects(sweptBounds)) continue;
            if ((shape.ClosestPoint(tip) - tip).sqrMagnitude <= radiusSquared ||
                (shape.ClosestPoint(previous) - previous).sqrMagnitude <= radiusSquared) return true;
            if (distance > .0001f && shape.Raycast(new Ray(previous, travel / distance), out _, distance)) return true;
            sweepLayers |= 1 << shape.gameObject.layer;
        }
        // Cover grazing crossings too: a centre-line ray alone has no hook thickness.
        return sweepLayers != 0 && distance > .0001f &&
            _physicsScene.SphereCast(previous, radius, travel / distance, out var hit, distance,
                sweepLayers, QueryTriggerInteraction.Ignore) && hit.rigidbody == Body;
    }

    private void OnCollisionStay(Collision collision)
    {
        CheckImpact(collision);
        for (int i = 0; i < collision.contactCount; i++)
            if (collision.GetContact(i).normal.y > 0.5f) { _lastSupportTime = Time.time; break; }
    }

    private void OnCollisionEnter(Collision collision) => CheckImpact(collision);

    private void CheckImpact(Collision collision)
    {
        if (!isActiveAndEnabled || IsBroken || IsDelivered || Body == null) return;
        ApplyImpact(collision.impulse.magnitude);
    }

    public void ApplyImpact(float impulse)
    {
        if (IsBroken || IsDelivered || impulse <= breakingImpulse) return;
        IsBroken = true;
        IsAttached = false;
        if (brokenVisual != null)
        {
            if (_intactRenderer != null) _intactRenderer.enabled = false;
            brokenVisual.SetActive(true);
        }
        Broken?.Invoke(this);
    }

    public void PickUp()
    {
        if (!CanAttach) return;
        IsAttached = true;
        WasPickedUp = true;
        Body.WakeUp();
        MissionEvents.CargoPickedUp?.Invoke();
    }

    public void Release()
    {
        if (IsAttached) LastReleasePosition = transform.position;
        IsAttached = false;
    }

    public void Deliver()
    {
        if (!WasPickedUp || IsAttached || IsDelivered || IsBroken) return;
        IsDelivered = true;
        MissionEvents.CargoDelivered?.Invoke();
    }
}
