using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

public sealed class ComfortSettingsPageView : MonoBehaviour
{
    [SerializeField] private Button movement, turning;
    [SerializeField] private Slider walkSpeed, turnSpeed, snapAngle;
    [SerializeField] private TMP_Text movementLabel, turningLabel, walkLabel, turnLabel, angleLabel;
    private IEventBus bus;
    private IComfortSettings settings;

    [Inject]
    public void Construct(IEventBus events, IComfortSettings value)
    {
        bus = events; settings = value; settings.Changed += Refresh;
    }
    private void Awake()
    {
        movement.onClick.AddListener(ChangeMovement);
        turning.onClick.AddListener(ChangeTurning);
        walkSpeed.onValueChanged.AddListener(ChangeWalk);
        turnSpeed.onValueChanged.AddListener(ChangeTurn);
        snapAngle.onValueChanged.AddListener(ChangeAngle);
    }
    private void OnEnable() => Refresh();
    private void OnDisable() => PlayerPrefs.Save();
    private void Send(ComfortOption option, float value) => bus.Publish(new SetComfortRequest { Option = option, Value = value });
    private void ChangeMovement() => Send(ComfortOption.Teleport, settings.Teleport ? 0 : 1);
    private void ChangeTurning() => Send(ComfortOption.SmoothTurn, settings.SmoothTurn ? 0 : 1);
    private void ChangeWalk(float value) => Send(ComfortOption.WalkSpeed, value);
    private void ChangeTurn(float value) => Send(ComfortOption.TurnSpeed, value);
    private void ChangeAngle(float value) => Send(ComfortOption.SnapAngle, value * 15);

    private void Refresh()
    {
        if (settings == null) return;
        movementLabel.text = "Перемещение: " + (settings.Teleport ? "телепортация" : "плавное");
        turningLabel.text = "Поворот: " + (settings.SmoothTurn ? "плавный" : "на угол");
        walkSpeed.transform.parent.gameObject.SetActive(!settings.Teleport);
        turnSpeed.transform.parent.gameObject.SetActive(settings.SmoothTurn);
        snapAngle.transform.parent.gameObject.SetActive(!settings.SmoothTurn);
        walkSpeed.SetValueWithoutNotify(settings.WalkSpeed);
        turnSpeed.SetValueWithoutNotify(settings.TurnSpeed);
        snapAngle.SetValueWithoutNotify(settings.SnapAngle / 15);
        walkLabel.text = $"Скорость ходьбы: {settings.WalkSpeed:0.0} м/с";
        turnLabel.text = $"Скорость поворота: {settings.TurnSpeed:0}°/с";
        angleLabel.text = $"Угол поворота: {settings.SnapAngle:0}°";
    }
    private void OnDestroy()
    {
        if (settings != null) settings.Changed -= Refresh;
        movement.onClick.RemoveListener(ChangeMovement); turning.onClick.RemoveListener(ChangeTurning);
        walkSpeed.onValueChanged.RemoveListener(ChangeWalk); turnSpeed.onValueChanged.RemoveListener(ChangeTurn);
        snapAngle.onValueChanged.RemoveListener(ChangeAngle);
    }
}
