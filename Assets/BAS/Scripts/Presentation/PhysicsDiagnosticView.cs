using System;
using System.Linq;
using BAS.Application;
using BAS.Domain;
using UnityEngine;
using UnityEngine.UIElements;

namespace BAS.Presentation
{
    public sealed class PhysicsDiagnosticView
    {
        readonly DropdownField profile, target;
        readonly VisualElement marker, arena;
        readonly Label module, values;
        readonly SimulationEngine engine;
        SimulationSession current;
        long lastStep = -1;
        int selected;

        public PhysicsDiagnosticView(VisualElement host, VisualElement inspector, SimulationEngine engine, Action<CommandResult> report)
        {
            this.engine = engine;
            module = new Label { name = "physics-module" };
            module.AddToClassList("note");
            host.Add(module);
            var profiles = Enum.GetValues(typeof(PhysicsProfile)).Cast<PhysicsProfile>().Select(SimulationEngine.ProfileName).ToList();
            profile = new DropdownField("Диагностический профиль", profiles, 0) { name = "profile" };
            host.Add(profile);
            profile.RegisterValueChangedCallback(e => report(engine.SetProfile((PhysicsProfile)profile.index)));
            var note = new Label("Выбор до пуска и на паузе. Автопилот и исполнение алгоритмов отключены.");
            note.AddToClassList("note");
            host.Add(note);
            target = new DropdownField("Аппарат") { name = "body" };
            host.Add(target);
            target.RegisterValueChangedCallback(e =>
            {
                selected = target.index;
                lastStep = -1;
                Refresh(engine.Session);
            });
            arena = new VisualElement { name = "arena" };
            arena.AddToClassList("arena");
            inspector.Add(arena);
            var horizontal = new VisualElement();
            var vertical = new VisualElement();
            horizontal.AddToClassList("axis");
            vertical.AddToClassList("axis");
            horizontal.style.width = vertical.style.height = Length.Percent(100);
            horizontal.style.height = vertical.style.width = 1;
            horizontal.style.top = vertical.style.left = Length.Percent(50);
            arena.Add(horizontal);
            arena.Add(vertical);
            marker = new VisualElement { name = "position" };
            marker.AddToClassList("marker");
            arena.Add(marker);
            values = new Label { name = "body-values" };
            values.AddToClassList("physical-values");
            inspector.Add(values);
        }

        static string Format(Coordinates p) => $"({p.x:F3}, {p.y:F3}, {p.z:F3})";

        public void Refresh(SimulationSession session)
        {
            bool ready = session != null && session.PhysicsReady && session.State != SimulationState.Faulted;
            module.text = "Физический модуль: Unity Physics · " +
                (session == null ? "ожидание подготовки" : ready ? "готов" : "недоступен");
            profile.SetEnabled(ready && (engine.State == SimulationState.Ready || engine.State == SimulationState.Paused));
            target.style.display = values.style.display = arena.style.display =
                session == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (session == null) return;
            profile.SetValueWithoutNotify(SimulationEngine.ProfileName(session.Profile));
            if (current != session)
            {
                current = session;
                lastStep = -1;
                selected = 0;
                target.label = $"Аппарат · всего {session.Drones.Count}";
                target.choices = session.Drones.Select(d => $"{d.Name} · {d.Id}").ToList();
                target.SetValueWithoutNotify(target.choices[0]);
            }
            if (selected < 0 || selected >= session.Drones.Count || lastStep == session.Steps) return;
            lastStep = session.Steps;
            var drone = session.Drones[selected];
            var p = drone.Position;
            bool inside = Mathf.Abs(p.x) <= session.Arena.x/2 && Mathf.Abs(p.z) <= session.Arena.z/2;
            marker.visible = inside;
            marker.style.left = Length.Percent(100 * (.5f + p.x/session.Arena.x));
            marker.style.top = Length.Percent(100 * (.5f - p.z/session.Arena.z));
            string location = inside ? "Вид сверху · +X вправо, +Z вверх" : "За пределами арены";
            values.text = $"{location}   ·   Высота Y {p.y:F3} м\n" +
                $"XYZ, м  {Format(p)}\nСкорость, м/с  {Format(drone.LinearVelocity)}\n" +
                $"Ориентация XYZ, °  {Format(drone.Orientation)}\nУгловая скорость, рад/с  {Format(drone.AngularVelocity)}\n" +
                $"Контакты: {drone.Contacts}   ·   Пол: {(drone.OnGround ? "да" : "нет")}";
        }
    }
}
