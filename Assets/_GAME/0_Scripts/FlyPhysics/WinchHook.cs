using UnityEngine;

public sealed class WinchHook : MonoBehaviour
{
    private FlightWinch _owner;
    public void Initialize(FlightWinch owner) => _owner = owner;
    private void OnTriggerEnter(Collider other) => Contact(other);
    private void OnTriggerStay(Collider other) => Contact(other);
    private void Contact(Collider other)
    {
        if (_owner == null || !_owner.CanCapture) return;
        if (other.attachedRigidbody != null && other.attachedRigidbody.TryGetComponent<Cargo>(out var cargo))
            _owner.TryAttach(cargo);
    }
}
