using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public sealed class TutorialFinishHoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    public const float HoldDuration = 1.5f;
    [SerializeField] private TutorialMissionPanel owner;
    [SerializeField] private Button button;
    [SerializeField] private TutorialHoldProgress progress;
    private Coroutine _holding;
    private int _pointerId;
    private bool _pressed;
    private float _elapsed;

    public void OnPointerDown(PointerEventData data)
    {
        if (_pressed || data.button != PointerEventData.InputButton.Left ||
            !isActiveAndEnabled || owner == null || button == null || !button.IsInteractable()) return;
        _pointerId = data.pointerId;
        _pressed = true;
        _elapsed = 0f;
        _holding = StartCoroutine(Hold());
    }

    private IEnumerator Hold()
    {
        while (_pressed)
        {
            yield return null;
            if (!button.IsInteractable()) { CancelHold(); yield break; }
            AdvanceHold(Time.unscaledDeltaTime);
        }
    }

    private void AdvanceHold(float deltaTime)
    {
        if (!_pressed) return;
        _elapsed += deltaTime;
        if (progress != null) progress.SetProgress(_elapsed / HoldDuration);
        if (_elapsed < HoldDuration) return;
        _pressed = false;
        _holding = null;
        if (progress != null) progress.SetProgress(0f);
        owner.FinishTutorial();
    }

    public void OnPointerUp(PointerEventData data) { if (data.pointerId == _pointerId) CancelHold(); }
    public void OnPointerExit(PointerEventData data) { if (data.pointerId == _pointerId) CancelHold(); }
    public void CancelHold()
    {
        if (_holding != null) StopCoroutine(_holding);
        _holding = null;
        _pressed = false;
        _elapsed = 0f;
        if (progress != null) progress.SetProgress(0f);
    }
    private void OnDisable() => CancelHold();
    private void OnApplicationFocus(bool focused) { if (!focused) CancelHold(); }
    private void OnApplicationPause(bool paused) { if (paused) CancelHold(); }
}
