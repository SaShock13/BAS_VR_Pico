using System;
using TMPro;
using UnityEngine;

public sealed class ConfirmationView : MonoBehaviour
{
    [SerializeField] private GameObject panel;
    [SerializeField] private TMP_Text message;
    private Action _pending;
    public event Action<bool> VisibilityChanged;

    public void Show(string text, Action confirmed)
    {
        if (!isActiveAndEnabled) return;
        LocalizedGameText.Set(message, text);
        _pending = confirmed;
        panel.transform.SetAsLastSibling();
        panel.SetActive(true);
        VisibilityChanged?.Invoke(true);
    }

    public void Confirm()
    {
        var confirmed = _pending;
        Cancel();
        confirmed?.Invoke();
    }

    public void Cancel()
    {
        _pending = null;
        if (panel == null || !panel.activeSelf) return;
        panel.SetActive(false);
        VisibilityChanged?.Invoke(false);
    }

    private void OnDisable() => Cancel();
}
