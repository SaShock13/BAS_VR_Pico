using System;
using Pico.Platform;
using UnityEngine;
using Zenject;

public class MissionViewController : MonoBehaviour
{
    [Inject] private ITabletService _tablet;
    [Inject] private INotificationService _notification;
    [Inject] private IUserActivityService _userActivity;
    [Inject] private IEventBus _events;

    private void OnEnable()
    {
        MissionEvents.MissionCompleted += OnMissionCompleted;
        MissionEvents.MissionFailed += OnMissionFailed;
        MissionEvents.MissionStopped += OnMissionCompleted;
        MissionEvents.ObjectiveChanged += OnObjectiveChanged;
    }


    private void OnDisable()
    {
        MissionEvents.MissionCompleted -= OnMissionCompleted;
        MissionEvents.MissionFailed -= OnMissionFailed;
        MissionEvents.MissionStopped -= OnMissionCompleted;
        MissionEvents.ObjectiveChanged -= OnObjectiveChanged;
    }

    private void OnMissionCompleted(string name)
    {
        Debug.Log("+++++++++++Mission Completed");
        _tablet.ClearMission();
    }

    private void OnMissionFailed(string name, string reason)
    {
        _tablet.ClearMission();
    }

    private void OnObjectiveChanged(MissionObjectiveInfo info)
    {
        Debug.Log($"++++++++++Objective: {info.Objective}  MissionName {info.MissionName}");

        _tablet.SetMission(info);
        _userActivity.NotifyActivity();
        if (info.ShowNotification)
        {
            if (info.NotificationLifetime != null)
                _events.Publish(new MissionToastRequest(new ToastNotification(info.Objective,
                    NotificationType.Info, info.NotificationDuration, lifetime: info.NotificationLifetime)));
            else _notification.Info(info.Objective, info.NotificationDuration);
        }
    }
}
