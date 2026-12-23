using UnityEngine;

public class MissionContext
{
    public Transform Player;

    public MissionController Controller;

    public float ElapsedMissionTime;
    public MissionDefinition Definition;
    public string TutorialDroneId;
    public string TutorialBodyId;
    public System.Action CompletionNotificationDismissed;
    public System.Action CompletionNotificationCancelled;
}
