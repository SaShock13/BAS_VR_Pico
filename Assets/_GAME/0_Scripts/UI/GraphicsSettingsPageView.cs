using UnityEngine;

public sealed class GraphicsSettingsPageView : MonoBehaviour
{
    [SerializeField] private GameObject graphicsPage;
    [SerializeField] private GameObject[] settingsControls;

    private void OnEnable() => CloseGraphics();
    public void OpenGraphics() => Show(true);
    public void CloseGraphics() => Show(false);

    private void Show(bool graphics)
    {
        graphicsPage.SetActive(graphics);
        foreach (var control in settingsControls)
            if (control != null) control.SetActive(!graphics);
    }
}
