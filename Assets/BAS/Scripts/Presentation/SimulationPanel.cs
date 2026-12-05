using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine.UIElements;
using BAS.Application;
using BAS.Domain;
using static BAS.Domain.SimulationState;

namespace BAS.Presentation
{
    public sealed class SimulationPanel : IDisposable
    {
        readonly SimulationEngine engine;
        readonly Label summary, timer, log, error;
        readonly PhysicsDiagnosticView diagnostics;
        readonly AlgorithmPanel algorithms;
        readonly DropdownField speed;
        readonly Dictionary<Button, Func<bool>> availability = new Dictionary<Button, Func<bool>>();
        readonly IVisualElementScheduledItem refresh;
        long revision = -1;
        SimulationSession shown;

        public static string StateName(SimulationState state) => state switch
        {
            Idle => "Ожидание сценария", Ready => "Готово к запуску", Running => "Выполняется",
            Paused => "Пауза", Stopped => "Остановлено", Faulted => "Ошибка ядра", _ => state.ToString()
        };

        public SimulationPanel(VisualElement host, VisualElement inspector, SimulationEngine engine, Action back,
            Func<string,string,string> source = null)
        {
            this.engine = engine;
            Label Line(string style = "note")
            {
                var label = new Label();
                label.AddToClassList(style);
                host.Add(label);
                return label;
            }
            summary = Line("heading");
            timer = Line();
            var actions = new VisualElement();
            actions.AddToClassList("actions");
            host.Add(actions);
            void ActionButton(string name, Func<CommandResult> command, Func<bool> enabled)
            {
                var button = new Button(() => Report(command())) { text = name };
                actions.Add(button);
                availability.Add(button, enabled);
            }
            ActionButton("Пуск", engine.Start, () => engine.State == Ready);
            ActionButton("Пауза", engine.Pause, () => engine.State == Running);
            ActionButton("Продолжить", engine.Resume, () => engine.State == Paused);
            ActionButton("Один шаг", engine.Step, () => engine.State == Paused);
            ActionButton("Стоп", engine.Stop, () => engine.Active);
            ActionButton("Сброс", engine.Reset, () => engine.CanReset);
            ActionButton("Перезапуск", engine.Restart, () => engine.CanRestart);
            speed = new DropdownField("Скорость симуляции", SimulationEngine.Speeds.Select(v => $"{v}×").ToList(), 2);
            host.Add(speed);
            speed.RegisterValueChangedCallback(e => Report(engine.SetSpeed(SimulationEngine.Speeds[speed.index])));
            error = Line("error");
            algorithms = new AlgorithmPanel(host,engine,source);
            diagnostics = new PhysicsDiagnosticView(host, inspector, engine, Report);
            host.Add(new Button(back) { text = "Вернуться в редактор" });
            Line("heading").text = "Журнал событий";
            log = Line();
            engine.StateChanged += StateChanged;
            refresh = host.schedule.Execute(Refresh).Every(100);
            Refresh();
        }

        void StateChanged(SimulationState state) => Refresh();

        void Report(CommandResult result)
        {
            error.text = result.Success ? "" : result.Message;
            Refresh();
        }

        void Refresh()
        {
            var session = engine.Session;
            diagnostics.Refresh(session);
            algorithms.Refresh();
            if (session != null)
                timer.text = $"Время {session.Seconds:F2} с   ·   Шаги {session.Steps}   ·   Скорость {session.Speed}×";
            if (revision == engine.Log.Revision) return;
            revision = engine.Log.Revision;
            foreach (var pair in availability) pair.Key.SetEnabled(pair.Value());
            speed.SetEnabled(engine.Active || engine.State == Ready);
            summary.text = StateName(engine.State);
            if (session != null)
            {
                summary.text += $"   ·   {session.Name}\nЗапуск {session.RunId:N}";
                if (session.Reason == StopReason.TimeLimitReached) summary.text += "\nДостигнут лимит времени";
                if (session.Reason == StopReason.User) summary.text += "\nОстановлено пользователем";
                if (session.Reason == StopReason.Disposed) summary.text += "\nФизическая сцена освобождена";
                if (shown != session)
                {
                    shown = session;
                    error.text = "";
                }
                if (session.Error != null) error.text = session.Error;
                speed.SetValueWithoutNotify($"{session.Speed}×");
            }
            log.text = string.Join("\n", engine.Log.Events.Reverse().Take(50).Select(e =>
                $"{e.Utc:HH:mm:ss} UTC · {e.Seconds:F2} с · {e.RunId.ToString("N").Substring(0, 6)} · " +
                (e.Level == EventLevel.Warning ? "Внимание · " : e.Level == EventLevel.Error ? "Ошибка · " : "") + e.Message));
        }

        public void Dispose()
        {
            refresh.Pause();
            diagnostics.Dispose();
            engine.StateChanged -= StateChanged;
        }
    }
}
