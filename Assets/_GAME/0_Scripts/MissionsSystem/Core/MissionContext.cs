using UnityEngine;

public class MissionContext
{
    public Transform Player;

    public MissionController Controller;

    public float ElapsedMissionTime;
    public MissionDefinition Definition;
    public NotificationLifetime NotificationLifetime;
    public string TutorialDroneId;
    public string TutorialBodyId;
    public string TutorialDisassemblyPartId;
    public string TutorialDisassemblySocketId;
    public string TutorialDisassemblyParentId;
    public System.Action CompletionNotificationDismissed;
    public System.Action CompletionNotificationCancelled;
}
