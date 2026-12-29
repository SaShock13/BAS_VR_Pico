using UnityEngine;
using UnityEngine.UI;

/// <summary>One headset-fit check per application launch, before the boot menu.</summary>
public sealed class HeadsetFitView : MonoBehaviour
{
    [SerializeField] private GameObject panel;
    [SerializeField] private CanvasGroup menu;
    [SerializeField] private Button ready;
    private static bool completed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession() => completed = false;

    private void Awake()
    {
        ready.onClick.AddListener(Complete);
        SetVisible(!completed);
    }

    private void Complete()
    {
        completed = true;
        SetVisible(false);
    }

    private void SetVisible(bool visible)
    {
        menu.alpha = visible ? 0 : 1;
        menu.interactable = !visible;
        menu.blocksRaycasts = !visible;
        panel.SetActive(visible);
    }

    private void OnDestroy() => ready.onClick.RemoveListener(Complete);
}
