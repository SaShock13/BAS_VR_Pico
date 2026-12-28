using UnityEngine;
using UnityEngine.SceneManagement;

public class Cargo : MonoBehaviour
{
    public Rigidbody Body { get; private set; }
    public bool IsAttached { get; private set; }
    public bool WasPickedUp { get; private set; }
    public bool IsDelivered { get; private set; }
    private Collider[] _captureShapes;
    private PhysicsScene _physicsScene;
    private float _lastSupportTime = float.NegativeInfinity;
    public bool HasSupport => Time.time - _lastSupportTime <= Time.fixedDeltaTime * 2f ||
        (_lastSupportTime > float.NegativeInfinity && Body != null && Body.IsSleeping());
    public bool CanAttach => isActiveAndEnabled && !IsAttached && !IsDelivered && Body != null && !Body.isKinematic;

    private void Awake()
    {
        Body = GetComponent<Rigidbody>();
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
        for (int i = 0; i < collision.contactCount; i++)
            if (collision.GetContact(i).normal.y > 0.5f) { _lastSupportTime = Time.time; break; }
    }

    public void PickUp()
    {
        if (!CanAttach) return;
        IsAttached = true;
        WasPickedUp = true;
        Body.WakeUp();
        MissionEvents.CargoPickedUp?.Invoke();
    }

    public void Release() => IsAttached = false;

    public void Deliver()
    {
        if (!WasPickedUp || IsAttached || IsDelivered) return;
        IsDelivered = true;
        MissionEvents.CargoDelivered?.Invoke();
    }
}
