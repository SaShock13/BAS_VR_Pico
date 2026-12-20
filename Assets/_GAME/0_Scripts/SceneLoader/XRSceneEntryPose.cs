using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;

[RequireComponent(typeof(XROrigin))]
public sealed class XRSceneEntryPose : MonoBehaviour
{
    private Vector3 _floorPosition;
    private Vector3 _forward;
    private bool _hasSpawn;
    private bool _initialPoseReady;

    public void SetSpawn(Transform spawn)
    {
        var rig = GetComponent<XROrigin>();
        _hasSpawn = true;
        _floorPosition = spawn.position;
        _forward = spawn.forward;
        if (_initialPoseReady)
            ApplyPose(rig);
        else
            rig.Origin.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
    }

    private IEnumerator Start()
    {
        var rig = GetComponent<XROrigin>();
        if (!_hasSpawn)
        {
            _floorPosition = rig.Origin.transform.position;
            _forward = rig.Origin.transform.forward;
        }

        // Let the pose driver apply the first headset pose before removing its horizontal offset.
        float deadline = Time.realtimeSinceStartup + 1f;
        do
        {
            yield return null;
            var headset = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (headset.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && tracked)
                break;
        }
        while (Time.realtimeSinceStartup < deadline);

        _initialPoseReady = true;
        ApplyPose(rig);
    }

    private void ApplyPose(XROrigin rig)
    {
        if (rig.Camera == null) return;
        var controller = rig.Origin.GetComponent<CharacterController>();
        bool controllerEnabled = controller != null && controller.enabled;
        if (controllerEnabled) controller.enabled = false;
        rig.MatchOriginUpCameraForward(Vector3.up, _forward);
        var height = rig.Camera.transform.position.y - rig.Origin.transform.position.y;
        rig.MoveCameraToWorldLocation(_floorPosition + Vector3.up * height);
        if (controllerEnabled) controller.enabled = true;
    }
}
