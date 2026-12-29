using UnityEngine;
using UnityEngine.UI;
using Zenject;

// Uses Button.onClick, including XR UI activation and keyboard/controller Submit.
[DisallowMultipleComponent]
[RequireComponent(typeof(Button))]
public sealed class SFXButtonSound : MonoBehaviour
{
    [Inject] private IEventBus _eventBus;
    // First persistent onClick listener, before actions that can unload the scene.
    public void Play()
    {
        // Runtime-created keyboard keys may not have been injected by the scene context.
        // Optional click audio must not interrupt the button's remaining actions.
        _eventBus?.Publish(new PlaySFXRequest { SFXId = SFXId.UIClick });
    }
}
