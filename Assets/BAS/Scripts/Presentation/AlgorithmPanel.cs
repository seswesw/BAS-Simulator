using System;
using System.Linq;
using BAS.Application;
using UnityEngine.UIElements;

namespace BAS.Presentation
{
    public sealed class AlgorithmPanel
    {
        readonly SimulationEngine engine;
        readonly Func<string,string,string> read;
        readonly Foldout section = new Foldout { text = "Алгоритмы · BAS Script", name = "program-panel" };
        readonly Label status = new Label { name = "program-status", enableRichText = false };
        readonly Label output = new Label { name = "program-console", enableRichText = false };
        readonly Button prepare, start, stop, clear;
        string file, problem;
        Guid run;
        long shown = -1;
        int count = -1;

        public AlgorithmPanel(VisualElement host, SimulationEngine engine, Func<string,string,string> read)
        {
            this.engine = engine;
            this.read = read;
            host.Add(section);
            var note = new Label("Учебный BAS Script — не полноценный Python. Диагностический режим, без управления полётом. Выбор аппарата общий. При смене программа сбрасывается.");
            note.AddToClassList("note");
            section.Add(note);
            var actions = new VisualElement();
            actions.AddToClassList("actions");
            section.Add(actions);
            Button Add(string text, Action action)
            {
                var button = new Button(()=> { problem = ""; action(); Refresh(); }) { text = text };
                actions.Add(button);
                return button;
            }
            prepare = Add("Подготовить программу",()=>{
                try { engine.PrepareProgram(read(engine.Session.ScenarioId,engine.Algorithm.File)); }
                catch (Exception) { problem = "Не удалось прочитать UTF-8 до 32 КиБ. Проверьте привязку в A1."; }
            });
            start = Add("Запустить",()=>engine.StartProgram());
            stop = Add("Остановить",engine.StopProgram);
            clear = Add("Очистить консоль",engine.Algorithm.ClearConsole);
            status.AddToClassList("program-status");
            section.Add(status);
            var scroll = new ScrollView();
            scroll.AddToClassList("program-output");
            output.AddToClassList("program-status");
            scroll.Add(output);
            section.Add(scroll);
        }

        public void Refresh()
        {
            var p = engine.Algorithm;
            section.style.display = engine.Session == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (engine.Session == null) return;
            if (run != p.RunId || file != p.File)
            {
                run = p.RunId;
                file = p.File;
                problem = "";
                shown = -1;
            }
            bool bas = file?.EndsWith(".bas",StringComparison.OrdinalIgnoreCase) == true;
            bool active = p.State == ProgramState.Running;
            prepare.SetEnabled(read != null && bas && engine.CanProgram && !active);
            start.SetEnabled(engine.CanProgram && p.Source != null && !active);
            stop.SetEnabled(active);
            clear.SetEnabled(p.Count != 0);
            var title = p.State switch
            {
                ProgramState.Ready => "Готова", ProgramState.Running => "Включена",
                ProgramState.Error => "Ошибка", ProgramState.Stopped => "Остановлена", _ => "Не загружена"
            };
            string details = !bas ? "В A1 откройте «Алгоритмы» → «Редактор BAS Script» и сохраните пример .bas. Затем подготовьте сценарий заново." :
                problem != "" ? problem : p.Error;
            string last = p.LastTime.HasValue ? $"{p.LastTime:F2} с" : "—";
            status.text = $"{engine.Session.Drones.First(d=>d.Id==p.DroneId).Name} · {p.Language} {p.Version} · {file}\n" +
                $"{title} · вызовов {p.Calls} · последний {last} · пропущено {p.Skipped} · {p.LastMilliseconds:F2} мс\n" +
                (string.IsNullOrEmpty(details) ? "Подпись · " + p.Label : details);
            if (shown == p.Calls && count == p.Count) return;
            shown = p.Calls;
            count = p.Count;
            output.text = count == 0 ? "Консоль · нет сообщений" : string.Join("\n",p.Output.Split('\n').Reverse());
        }
    }
}
