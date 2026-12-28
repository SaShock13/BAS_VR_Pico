using TMPro;
using UnityEngine;

public sealed class TabletMissionView : MonoBehaviour
{
    [SerializeField]
    private TMP_Text _missionName;

    [SerializeField]
    private TMP_Text _currentStep;

    [SerializeField]
    private TMP_Text _progress;

    [SerializeField]
    private GameObject _content;

    public void UpdateMission(
        TabletMissionState state)
    {
        if (state == null)
        {
            //_content.SetActive(false);// Может пользователь сам будет убирать панель?
            LocalizedGameText.Set(_missionName, "Нет активной миссии");

            LocalizedGameText.Set(_currentStep, "Нет активных задач");

            LocalizedGameText.Set(_progress, "");



            return;
        }

        //_content.SetActive(true);

        LocalizedGameText.Set(_missionName, state.MissionName);

        LocalizedGameText.Set(_currentStep, state.CurrentStepDefinition);

        LocalizedGameText.Set(_progress, $"{state.CurrentStepIndex+1}/{state.TotalSteps}");
    }
}