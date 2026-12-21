using UnityEngine;

[DisallowMultipleComponent]
public sealed class VideoAntennaTip : MonoBehaviour
{
    [SerializeField] private BoxCollider _volume;
    public BoxCollider Volume => _volume;
}
