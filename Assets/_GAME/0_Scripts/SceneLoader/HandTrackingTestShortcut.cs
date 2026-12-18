using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public sealed class HandTrackingTestShortcut : MonoBehaviour
{
    [SerializeField] private string destinationScene;

    private InputAction _openScene;
    private AsyncOperation _transition;

    private void OnEnable()
    {
        _openScene = new InputAction("Switch hand tracking test scene", InputActionType.Button);
        _openScene.AddBinding("<XRController>{LeftHand}/primary2DAxisClick");
        _openScene.performed += OnShortcut;
        _openScene.Enable();
    }

    private void OnDisable()
    {
        _openScene.performed -= OnShortcut;
        _openScene.Dispose();
    }

    private void OnShortcut(InputAction.CallbackContext context)
    {
        if (_transition == null)
            _transition = SceneManager.LoadSceneAsync(destinationScene, LoadSceneMode.Single);
    }
}
