using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

public sealed class ComfortSettingsPageView : MonoBehaviour
{
    [SerializeField] private Button movement, turning;
    [SerializeField] private Slider walkSpeed, turnSpeed, snapAngle;
    [SerializeField] private TMP_Text movementLabel, turningLabel, walkLabel, turnLabel, angleLabel;
    [SerializeField] private Toggle vignette;
    [SerializeField] private Slider vignetteFadeTime, vignetteStrength;
    [SerializeField] private TMP_Text vignetteFadeLabel, vignetteStrengthLabel;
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
        if (vignette) vignette.onValueChanged.AddListener(ChangeVignette);
        if (vignetteFadeTime) vignetteFadeTime.onValueChanged.AddListener(ChangeVignetteFade);
        if (vignetteStrength) vignetteStrength.onValueChanged.AddListener(ChangeVignetteStrength);
    }
    private void OnEnable() => Refresh();
    private void OnDisable() => PlayerPrefs.Save();
    private void Send(ComfortOption option, float value) => bus.Publish(new SetComfortRequest { Option = option, Value = value });
    private void ChangeMovement() => Send(ComfortOption.Teleport, settings.Teleport ? 0 : 1);
    private void ChangeTurning() => Send(ComfortOption.SmoothTurn, settings.SmoothTurn ? 0 : 1);
    private void ChangeWalk(float value) => Send(ComfortOption.WalkSpeed, value);
    private void ChangeTurn(float value) => Send(ComfortOption.TurnSpeed, value);
    private void ChangeAngle(float value) => Send(ComfortOption.SnapAngle, value * 15);
    private void ChangeVignette(bool value) => Send(ComfortOption.Vignette, value ? 1 : 0);
    private void ChangeVignetteFade(float value) => Send(ComfortOption.VignetteFadeTime, 1 / Mathf.Max(.5f, value));
    private void ChangeVignetteStrength(float value) => Send(ComfortOption.VignetteStrength, value);

    private void Refresh()
    {
        if (settings == null) return;
        LocalizedGameText.Set(movementLabel, "Перемещение: " + (settings.Teleport ? "телепортация" : "плавное"));
        LocalizedGameText.Set(turningLabel, "Поворот: " + (settings.SmoothTurn ? "плавный" : "на угол"));
        walkSpeed.transform.parent.gameObject.SetActive(!settings.Teleport);
        turnSpeed.transform.parent.gameObject.SetActive(settings.SmoothTurn);
        snapAngle.transform.parent.gameObject.SetActive(!settings.SmoothTurn);
        walkSpeed.SetValueWithoutNotify(settings.WalkSpeed);
        turnSpeed.SetValueWithoutNotify(settings.TurnSpeed);
        snapAngle.SetValueWithoutNotify(settings.SnapAngle / 15);
        LocalizedGameText.Set(walkLabel, $"Скорость ходьбы: {settings.WalkSpeed:0.0} м/с");
        LocalizedGameText.Set(turnLabel, $"Скорость поворота: {settings.TurnSpeed:0}°/с");
        LocalizedGameText.Set(angleLabel, $"Угол поворота: {settings.SnapAngle:0}°");
        if (vignette) vignette.SetIsOnWithoutNotify(settings.Vignette);
        if (vignetteFadeTime)
        {
            vignetteFadeTime.SetValueWithoutNotify(1 / settings.VignetteFadeTime);
            vignetteFadeTime.interactable = settings.Vignette;
            LocalizedGameText.Set(vignetteFadeLabel, $"Скорость появления: {1 / settings.VignetteFadeTime:0.0}×\nВремя: {settings.VignetteFadeTime:0.0} с");
        }
        if (vignetteStrength)
        {
            vignetteStrength.SetValueWithoutNotify(settings.VignetteStrength);
            vignetteStrength.interactable = settings.Vignette;
            LocalizedGameText.Set(vignetteStrengthLabel, $"Сила виньетки: {Mathf.Lerp(10, 50, settings.VignetteStrength):0}%");
        }
    }
    private void OnDestroy()
    {
        if (settings != null) settings.Changed -= Refresh;
        movement.onClick.RemoveListener(ChangeMovement); turning.onClick.RemoveListener(ChangeTurning);
        walkSpeed.onValueChanged.RemoveListener(ChangeWalk); turnSpeed.onValueChanged.RemoveListener(ChangeTurn);
        snapAngle.onValueChanged.RemoveListener(ChangeAngle);
        if (vignette) vignette.onValueChanged.RemoveListener(ChangeVignette);
        if (vignetteFadeTime) vignetteFadeTime.onValueChanged.RemoveListener(ChangeVignetteFade);
        if (vignetteStrength) vignetteStrength.onValueChanged.RemoveListener(ChangeVignetteStrength);
    }
}
