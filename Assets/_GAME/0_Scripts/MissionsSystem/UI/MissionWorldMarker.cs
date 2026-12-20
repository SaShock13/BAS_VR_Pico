using TMPro;
using UnityEngine;

public class MissionWorldMarker : MonoBehaviour
{
    [SerializeField] private TMP_Text distanceText;
    [SerializeField] private GameObject markerRoot;

    [SerializeField] private float offsetY = 1f;
    [SerializeField] private float floatAmplitude = 0.5f;
    [SerializeField] private float floatSpeed = 2f;

    private Transform _target;
    private Transform _player;
    private int _displayedMeters = -1;
    public Vector3 MarkerPosition => markerRoot.transform.position;

    public RectTransform CreateFeedMarker(Transform parent, out TMP_Text text)
    {
        var copy = Instantiate(markerRoot, parent, false);
        copy.SetActive(false);
        var rect = (RectTransform)copy.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.localRotation = Quaternion.identity;
        // The feed HUD uses larger canvas units than the mission canvas.
        rect.localScale = Vector3.one * 6f;
        text = copy.GetComponentInChildren<TMP_Text>(true);
        return rect;
    }

    public void Initialize(Transform player)
    {
        _player = player;
    }

    private void OnEnable()
    {
        MissionEvents.TargetChanged += OnTargetChanged;
    }

    private void OnDisable()
    {
        MissionEvents.TargetChanged -= OnTargetChanged;
    }

    private void Update()
    {
        if (_target == null || _player == null)
            return;

        float animatedOffset =
        offsetY +
        Mathf.Sin(Time.time * floatSpeed) * floatAmplitude;

        markerRoot.transform.position =
            _target.position + Vector3.up * animatedOffset;

        float distance =
            Vector3.Distance(
                _player.position,
                _target.position);

        int meters = Mathf.RoundToInt(distance);
        if (meters == _displayedMeters)
            return;
        _displayedMeters = meters;
        distanceText.SetText("{0}m", meters);
    }

    private void OnTargetChanged(
        Transform target)
    {
        _target = target;
        _displayedMeters = -1;

        markerRoot.SetActive(
            target != null);
    }
}
