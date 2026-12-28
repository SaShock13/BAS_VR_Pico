using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(TMP_Dropdown))]
public sealed class LocalizedGameDropdown : MonoBehaviour
{
    [SerializeField] private string[] sourceOptions;
    [SerializeField] private bool firstOptionOnly;
    private TMP_Dropdown target;
    private void OnEnable()
    {
        target = GetComponent<TMP_Dropdown>();
        BasLocalization.Changed += Refresh;
        Refresh();
    }
    private void OnDisable() => BasLocalization.Changed -= Refresh;
    private void Refresh()
    {
        if (!target || sourceOptions == null || target.options.Count != sourceOptions.Length) return;
        for (int i = 0; i < sourceOptions.Length; i++) target.options[i].text =
            firstOptionOnly && i > 0 ? sourceOptions[i] : BasLocalization.Translate(sourceOptions[i]);
        target.RefreshShownValue();
    }
    public static void SetOptions(TMP_Dropdown target, List<string> options, bool firstOptionOnly = false)
    {
        var binding = target.GetComponent<LocalizedGameDropdown>() ?? target.gameObject.AddComponent<LocalizedGameDropdown>();
        binding.target = target;
        binding.sourceOptions = options.ToArray();
        binding.firstOptionOnly = firstOptionOnly;
        target.AddOptions(options.Select((value,index) => firstOptionOnly && index > 0 ? value : BasLocalization.Translate(value)).ToList());
    }
}
