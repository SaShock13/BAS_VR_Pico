using UnityEngine;

public sealed class AssemblySettingsMenuView : MonoBehaviour
{
    [SerializeField] private GameObject settingsPage;
    [SerializeField] private GameObject[] mainControls;
    [SerializeField] private GameObject tutorialPage;

    public void OpenSettings() => Show(true);
    public void CloseSettings() => Show(false);
    public void OpenTutorials()
    {
        settingsPage.SetActive(false);
        foreach (var control in mainControls) control.SetActive(false);
        tutorialPage.GetComponentInChildren<TutorialMenuView>(true)?.SetMissionEntryAllowed(false);
        tutorialPage.SetActive(true);
    }
    public void CloseTutorials() => Show(false);
    private void OnEnable() => Show(false);

    private void Show(bool settings)
    {
        settingsPage.SetActive(settings);
        if (tutorialPage != null) tutorialPage.SetActive(false);
        foreach (var control in mainControls) control.SetActive(!settings);
        if (tutorialPage != null)
            tutorialPage.GetComponentInChildren<TutorialMenuView>(true)?.SetMissionEntryAllowed(!settings);
    }
}
