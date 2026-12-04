using System;
using System.Collections.Generic;
using BAS.Application;
using BAS.Domain;
using UnityEngine.UIElements;

namespace BAS.Presentation
{
    public sealed class SensorDiagnosticPanel
    {
        readonly Foldout section = new Foldout { name = "sensor-panel", value = true };
        readonly List<(int index, Label label)> cards = new List<(int, Label)>();
        Guid run;
        string selected;
        long lastStep = -1;

        public SensorDiagnosticPanel(VisualElement host)
        {
            section.AddToClassList("sensor-section");
            host.Add(section);
        }

        public void Refresh(SimulationEngine engine)
        {
            var session = engine.Session;
            section.style.display = session == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (session == null) return;
            var readings = engine.Readings;
            if (session.RunId != run || selected != engine.SelectedId)
            {
                section.Clear();
                cards.Clear();
                run = session.RunId;
                selected = engine.SelectedId;
                lastStep = -1;
                for (int i = 0; i < readings.Count; i++)
                {
                    if (readings[i].DroneId != selected) continue;
                    var card = new VisualElement();
                    card.AddToClassList("card");
                    var label = new Label { name = "sensor-" + readings[i].SensorId, enableRichText = false };
                    label.AddToClassList("sensor-reading");
                    card.Add(label);
                    section.Add(card);
                    cards.Add((i, label));
                }
                section.text = $"Датчики · {cards.Count} · учебные показания";
                if (cards.Count == 0)
                {
                    var empty = new Label("Для выбранного аппарата датчики не настроены.");
                    empty.AddToClassList("note");
                    section.Add(empty);
                }
            }
            if (!section.value || lastStep == session.Steps) return;
            lastStep = session.Steps;
            foreach (var card in cards) card.label.text = Format(readings[card.index]);
        }

        static string XYZ(Coordinates v) => $"({v.x:F3}, {v.y:F3}, {v.z:F3})";

        public static string Format(SensorReading r)
        {
            string type = r.Type == SensorType.GPS ? "GPS (локальная учебная модель)" : r.Type.ToString();
            string state = r.Status switch
            {
                SensorStatus.Available => "Доступно",
                SensorStatus.Disabled => "Отключён",
                SensorStatus.Error => "Ошибка",
                SensorStatus.Unavailable => "Недоступно",
                _ => "Ожидание"
            };
            string time = r.Step.HasValue ? $"{r.Seconds:F2} с · шаг {r.Step}" : "—";
            string limit = r.EffectiveHz > 0 && r.RequestedHz > r.EffectiveHz ? " · ограничено шагом" : "";
            string data = r.Status == SensorStatus.Available ? "" : "— " + r.Reason;
            if (r.Type == SensorType.GPS)
            {
                if (r.PositionMetres.HasValue) data = "XYZ, м " + XYZ(r.PositionMetres.Value);
                data += $" · погрешность до {r.Parameter:G} м";
            }
            else if (r.Type == SensorType.IMU)
            {
                if (r.OrientationDegrees.HasValue)
                    data = "Ориентация XYZ, ° " + XYZ(r.OrientationDegrees.Value) +
                        "\nУгловая скорость, рад/с " + XYZ(r.AngularRadiansPerSecond.Value);
                data += "\nУскорение и шум ускорения — не поддерживаются";
            }
            else if (r.Type == SensorType.Дальномер)
                data = "Расстояние до условного пола · " +
                    (r.DistanceMetres.HasValue ? $"{r.DistanceMetres:F3} м" : data) + $" · предел {r.Parameter:G} м";
            else
                data = $"Угол обзора {r.Parameter:G}° · " + (r.Enabled ? data :
                    "— получение изображения не реализовано в этой версии");
            return $"{r.Name} · {type} · {state}\n" +
                $"Задано {r.RequestedHz:G} Гц · эффективно {r.EffectiveHz:G} Гц{limit}\n" +
                $"Обновление {time} · замеров {r.Sequence}\n{data}";
        }
    }
}
