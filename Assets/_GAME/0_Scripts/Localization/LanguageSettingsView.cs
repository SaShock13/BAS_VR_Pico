using UnityEngine;
using UnityEngine.UI;
using Zenject;

public sealed class LanguageSettingsView : MonoBehaviour
{
    [SerializeField] private Button russian, english, chinese;
    private IEventBus events;
    [Inject] public void Construct(IEventBus value) => events = value;
    private void Awake()
    {
        russian.onClick.AddListener(SelectRussian);
        english.onClick.AddListener(SelectEnglish);
        chinese.onClick.AddListener(SelectChinese);
    }
    private void OnEnable() { BasLocalization.Changed += Refresh; Refresh(); }
    private void OnDisable() => BasLocalization.Changed -= Refresh;
    private void Refresh()
    {
        russian.interactable = BasLocalization.Ready && BasLocalization.LanguageCode != "ru";
        english.interactable = BasLocalization.Ready && BasLocalization.LanguageCode != "en";
        chinese.interactable = BasLocalization.Ready && BasLocalization.LanguageCode != "zh-Hans";
    }
    private void SelectRussian() => Select("ru");
    private void SelectEnglish() => Select("en");
    private void SelectChinese() => Select("zh-Hans");
    private void Select(string code) => events?.Publish(new SetLanguageRequest { Code = code });
    private void OnDestroy()
    {
        russian.onClick.RemoveListener(SelectRussian);
        english.onClick.RemoveListener(SelectEnglish);
        chinese.onClick.RemoveListener(SelectChinese);
    }
}
