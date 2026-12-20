using System.Text;
using UnityEngine;

public static class PartInfoText
{
    public static string Title(PartConfig config)
    {
        if (!string.IsNullOrWhiteSpace(config.DisplayName))
            return config.DisplayName.Trim();

        string assetName = config.Prefab != null ? config.Prefab.name : config.name;
        if (assetName.EndsWith("Config", System.StringComparison.Ordinal))
            assetName = assetName.Substring(0, assetName.Length - "Config".Length);

        string series = config.name.Split('_')[0];
        return config.PartType switch
        {
            PartType.BottomPlate => $"Нижняя пластина {series}",
            PartType.TopPlate => $"Верхняя пластина {series}",
            PartType.UnderPlate => $"Подрамная пластина {series}",
            PartType.ArmCover => $"Накладка луча {series} №{assetName.Substring(assetName.LastIndexOf('_') + 1)}",
            _ => assetName.Replace('_', ' ')
        };
    }

    public static string Description(PartConfig config)
    {
        if (!string.IsNullOrWhiteSpace(config.Description))
            return config.Description.Trim();

        return config.PartType switch
        {
            PartType.Body => "Корпус закрывает внутренние компоненты дрона.",
            PartType.BottomPlate => "Нижняя пластина служит основанием рамы для крепления деталей.",
            PartType.TopPlate => "Верхняя пластина закрывает раму сверху.",
            PartType.UnderPlate => "Пластина устанавливается под основанием рамы.",
            PartType.Arm or PartType.Rays => "Луч соединяет мотор с рамой.",
            PartType.Motor => "Мотор вращает пропеллер.",
            PartType.Propeller => "Пропеллер создаёт тягу при вращении.",
            PartType.Legs or PartType.SingleFoot or PartType.DoubleFoot => "Посадочная опора поддерживает дрон на поверхности.",
            PartType.Battery => "Аккумулятор питает электронику и моторы.",
            PartType.FlyController => "Полётный контроллер управляет движением дрона.",
            PartType.ArmCover => "Накладка закрывает луч рамы.",
            PartType.MotorCover => "Кожух закрывает мотор снаружи.",
            _ => "Описание отсутствует."
        };
    }

    public static string Characteristics(PartConfig config)
    {
        var text = new StringBuilder();
        void Line(string label, string value) { if (text.Length > 0) text.AppendLine(); text.Append(label).Append(": ").Append(value); }
        void Number(string label, float value, string unit) { if (value > 0) Line(label, value.ToString("0.###") + " " + unit); }
        Number("Масса", config.Mass * 1000, "г");
        if (config is BatteryConfig battery)
        {
            if (battery.CellCount > 0) Line("Число ячеек", battery.CellCount + "S");
            Number("Ёмкость", battery.CapacityMah, "мА·ч");
            Number("Напряжение", battery.NominalVoltage, "В");
            Number("Макс. ток разряда", battery.MaxDischargeCurrent, "А");
        }
        if (config is MotorConfig motor)
        {
            Number("Макс. тяга", motor.MaxThrust, "Н");
            Number("Макс. обороты", motor.MaxRPM, "об/мин");
            Number("Макс. ток", motor.MaxCurrent, "А");
            Line("Вращение", motor.RotationDirection.ToString());
        }
        if (config is FlightControllerConfig controller)
        {
            Line("Гироскоп", controller.HasGyro ? "Есть" : "Нет");
            Line("Акселерометр", controller.HasAccelerometer ? "Есть" : "Нет");
        }
        if (config is FrameConfig frame && frame.MaxMotors > 0) Line("Макс. число моторов", frame.MaxMotors.ToString());
        if (config.InfoCharacteristics != null)
            foreach (var entry in config.InfoCharacteristics)
                if (!string.IsNullOrWhiteSpace(entry.Label) && !string.IsNullOrWhiteSpace(entry.Value))
                    Line(entry.Label, entry.Value + (string.IsNullOrWhiteSpace(entry.Unit) ? "" : " " + entry.Unit));
        return text.ToString();
    }
}
