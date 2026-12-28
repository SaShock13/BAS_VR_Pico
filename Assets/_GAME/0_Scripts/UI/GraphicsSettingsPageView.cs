using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System;

public sealed class GraphicsSettingsPageView : MonoBehaviour
{
    [SerializeField] private GameObject graphicsPage;
    [SerializeField] private GameObject developerPage;
    [SerializeField] private GameObject validationPage;
    [SerializeField] private GameObject comfortPage;
    [SerializeField] private GameObject languagePage;
    [SerializeField] private GameObject[] settingsControls;
    [SerializeField] private float controllerChoiceY = -213f;

    private TMP_Text controllerLabel;
    private Toggle wiringToggle;

    private void OnEnable()
    {
        if (!controllerLabel) AddControllerChoice();
        if (!wiringToggle) AddWiringToggle();
        RefreshControllerChoice();
        RefreshWiringToggle();
        SparrowControllerModels.Changed += RefreshControllerChoice;
        DroneValidationSettings.Changed += RefreshWiringToggle;
        CloseGraphics();
    }

    private void OnDisable()
    {
        SparrowControllerModels.Changed -= RefreshControllerChoice;
        DroneValidationSettings.Changed -= RefreshWiringToggle;
    }

    private void AddWiringToggle()
    {
        if (!developerPage || !graphicsPage) return;
        var template = graphicsPage.GetComponentInChildren<Toggle>(true);
        if (!template) return;

        wiringToggle = Instantiate(template, developerPage.transform, false);
        wiringToggle.name = "WiringValidation";
        var rect = (RectTransform)wiringToggle.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = new Vector2(0, -48);
        LocalizedGameText.Set(wiringToggle.GetComponentInChildren<TMP_Text>(true), "Система проводки");
        wiringToggle.onValueChanged = new Toggle.ToggleEvent();
        wiringToggle.onValueChanged.AddListener(DroneValidationSettings.SetWiringValidation);
    }

    private void RefreshWiringToggle()
    {
        if (wiringToggle) wiringToggle.SetIsOnWithoutNotify(DroneValidationSettings.WiringValidation);
    }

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
        if (controllerLabel) LocalizedGameText.Set(controllerLabel, $"Контроллеры: {SparrowControllerModels.Title}");
    }
    public void OpenValidation() => Show(validationPage);
    public void OpenLanguage() => Show(languagePage);
    public void CloseLanguage() => Show(null);
    public void OpenComfort() => Show(comfortPage);
    public void CloseComfort() => Show(null);
    public void CloseValidation() => Show(null);
    public void OpenGraphics() => Show(graphicsPage);
    public void CloseGraphics() => Show(null);
    public void OpenDeveloper() => Show(developerPage);
    public void CloseDeveloper() => Show(null);

    private void Show(GameObject page)
    {
        graphicsPage.SetActive(page == graphicsPage);
        if (validationPage != null) validationPage.SetActive(page == validationPage);
        if (comfortPage != null) comfortPage.SetActive(page == comfortPage);
        if (languagePage != null) languagePage.SetActive(page == languagePage);
        if (developerPage != null) developerPage.SetActive(page == developerPage);
        foreach (var control in settingsControls)
            if (control != null) control.SetActive(page == null);
    }
}
