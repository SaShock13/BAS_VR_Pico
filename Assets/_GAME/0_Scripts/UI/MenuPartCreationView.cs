using System;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

// One event publisher for all preview buttons in this menu.
public class MenuPartCreationView : MonoBehaviour
{
    [Serializable]
    private struct Entry
    {
        public Button button;
        public PartConfig config;
        public Transform previewTransform;
    }

    [SerializeField] private Entry[] entries;
    [SerializeField] private Transform spawnPoint;
    [SerializeField, Min(0f)] private float buttonSpawnHeight;
    public bool SpawnAboveButtonForHands { get; set; }
    private IEventBus _eventBus;

    [Inject]
    public void Construct(IEventBus eventBus, MenuButtonHintService hints = null)
    {
        _eventBus = eventBus;
        if (entries == null) return;
        foreach (var entry in entries)
        {
            if (entry.button == null || entry.config == null) continue;
            var hover = entry.button.GetComponent<PartInfoPreviewHover>();
            if (hover == null) hover = entry.button.gameObject.AddComponent<PartInfoPreviewHover>();
            hover.Configure(entry.config, eventBus);
            if (hints != null) MenuButtonHintView.Attach(entry.button, "Part." + entry.config.PartType, hints);
            if (entry.button.TryGetComponent<MenuTooltip>(out var tooltip)) tooltip.enabled = false;
        }
    }

    public void RequestCreatePart(int index)
    {
        if (!isActiveAndEnabled || entries == null || index < 0 || index >= entries.Length) return;
        var entry = entries[index];
        if (entry.button == null || !entry.button.isActiveAndEnabled || !entry.button.IsInteractable() ||
            entry.config == null || string.IsNullOrWhiteSpace(entry.config.PartId)) return;
        if (_eventBus == null)
        {
            Debug.LogWarning("MenuPartCreationView: IEventBus is not injected.", this);
            return;
        }

        _eventBus.Publish(new Clean_CreatePartRequestEvent
        {
            PartId = entry.config.PartId,
            WorldPosition = SpawnAboveButtonForHands
                ? entry.button.transform.position + Vector3.up * 0.1f
                : spawnPoint != null
                ? spawnPoint.position
                : entry.button.transform.position + Vector3.up * buttonSpawnHeight,
            MenuCellHeight = SpawnAboveButtonForHands ? 0f : entry.button.transform is RectTransform cell
                ? cell.TransformVector(Vector3.up * cell.rect.height).magnitude : (float?)null,
            Timestamp = DateTime.UtcNow
        });
    }
}
