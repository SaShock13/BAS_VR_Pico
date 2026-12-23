using System.Collections.Generic;
using UnityEngine.InputSystem;

public static class ControllerButtonNames
{
    public static string Describe(InputAction action)
    {
        uint mask = ControllerButtonActionResolver.Resolve(action);
        if (mask == 0) return "";
        var names = new List<string>();
        Add(ControllerButtonHintId.PartsMenu, "Menu — меню на левом контроллере");
        Add(ControllerButtonHintId.LeftPrimary, "X — левый контроллер");
        Add(ControllerButtonHintId.LeftSecondary, "Y — левый контроллер");
        Add(ControllerButtonHintId.RightPrimary, "A — правый контроллер");
        Add(ControllerButtonHintId.RightSecondary, "B — правый контроллер");
        Add(ControllerButtonHintId.LeftTrigger, "Trigger — левый триггер под указательным пальцем");
        Add(ControllerButtonHintId.RightTrigger, "Trigger — правый триггер под указательным пальцем");
        Add(ControllerButtonHintId.LeftGrip, "Grip — левая боковая кнопка захвата");
        Add(ControllerButtonHintId.RightGrip, "Grip — правая боковая кнопка захвата");
        bool click = false;
        foreach (var binding in action.bindings)
            if (binding.effectivePath != null && binding.effectivePath.IndexOf("click", System.StringComparison.OrdinalIgnoreCase) >= 0)
                click = true;
        Add(ControllerButtonHintId.LeftThumbstick, click ? "нажатие левого стика" : "левый стик");
        Add(ControllerButtonHintId.RightThumbstick, click ? "нажатие правого стика" : "правый стик");
        return string.Join("; ", names);
        void Add(ControllerButtonHintId id, string label)
        { if ((mask & ControllerButtonActionResolver.Mask(id)) != 0) names.Add(label); }
    }
}
