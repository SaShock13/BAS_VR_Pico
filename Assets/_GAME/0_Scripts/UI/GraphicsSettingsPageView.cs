using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System;

public sealed class GraphicsSettingsPageView : MonoBehaviour
{
    [SerializeField] private GameObject graphicsPage;
    [SerializeField] private GameObject developerPage;
    [SerializeField] private GameObject[] settingsControls;
    [SerializeField] private float controllerChoiceY = -213f;

    private TMP_Text controllerLabel;

    private void OnEnable()
    {
        if (!controllerLabel) AddControllerChoice();
        RefreshControllerChoice();
        SparrowControllerModels.Changed += RefreshControllerChoice;
        CloseGraphics();
    }

    private void OnDisable() => SparrowControllerModels.Changed -= RefreshControllerChoice;

    private void AddControllerChoice()
    {
        var back = Array.Find(settingsControls, control => control && control.name == "Back");
        if (!back || !back.TryGetComponent<Button>(out _)) return;
        var choice = Instantiate(back, back.transform.parent, false);
        choice.name = "ControllerModelChoice";
        var rect = (RectTransform)choice.transform;
        rect.anchoredPosition = new Vector2(0, controllerChoiceY);
        rect.sizeDelta = new Vector2(650, 46);
        var button = choice.GetComponent<Button>();
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(SparrowControllerModels.Next);
        controllerLabel = choice.GetComponentInChildren<TMP_Text>(true);
        Array.Resize(ref settingsControls, settingsControls.Length + 1);
        settingsControls[settingsControls.Length - 1] = choice;
    }

    private void RefreshControllerChoice()
    {
        if (controllerLabel) controllerLabel.text = $"Контроллеры: {SparrowControllerModels.Title}";
    }
    public void OpenGraphics() => Show(graphicsPage);
    public void CloseGraphics() => Show(null);
    public void OpenDeveloper() => Show(developerPage);
    public void CloseDeveloper() => Show(null);

    private void Show(GameObject page)
    {
        graphicsPage.SetActive(page == graphicsPage);
        if (developerPage != null) developerPage.SetActive(page == developerPage);
        foreach (var control in settingsControls)
            if (control != null) control.SetActive(page == null);
    }
}
