using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using BAS.Domain;
using Node = BAS.Application.BasParser.Node;

namespace BAS.Application
{
    public enum ProgramState { NotLoaded, Ready, Running, Stopped, Error }

    // One diagnostic VM per selection. The evaluator has no reference to the engine or the scene.
    public sealed class AlgorithmRuntime
    {
        readonly Dictionary<string,object> locals = new Dictionary<string,object>();
        readonly Dictionary<string,int> channels = new Dictionary<string,int>(StringComparer.Ordinal);
        readonly Queue<string> console = new Queue<string>();
        readonly Stopwatch watch = new Stopwatch();
        List<Node> code;
        IReadOnlyList<SensorReading> readings;
        int operations, writes, frameCalls;
        long lastStep, nextStep;
        public Guid RunId { get; private set; }
        public string DroneId { get; private set; }
        public string File { get; private set; }
        public string Version { get; private set; }
        public string Language { get; private set; }
        public string Source { get; private set; }
        public string Label { get; private set; }
        public string Error { get; private set; }
        public ProgramState State { get; private set; }
        public long Calls { get; private set; }
        public long Skipped { get; private set; }
        public double? LastTime { get; private set; }
        public double LastMilliseconds => watch.Elapsed.TotalMilliseconds;
        public int Count => console.Count;
        public string Output => string.Join("\n",console);

        internal void Bind(SimulationSession session, string drone, IReadOnlyList<SensorReading> sensors)
        {
            Reset();
            code = null;
            Source = null;
            State = ProgramState.NotLoaded;
            RunId = session.RunId;
            DroneId = drone;
            var a = session.Snapshot().drones.First(d => d.id == drone).algorithm;
            File = a.file;
            Version = a.version;
            Language = a.language;
            readings = sensors;
            channels.Clear();
            for (int i = 0; i < sensors.Count; i++)
            {
                var r = sensors[i];
                if (r.DroneId != drone || r.RunId != RunId) continue;
                channels["@" + r.SensorId] = i;
                if (!r.Name.StartsWith("@",StringComparison.Ordinal))
                    channels[r.Name] = channels.ContainsKey(r.Name) ? -1 : i;
            }
        }

        void Reset()
        {
            console.Clear();
            locals.Clear();
            Label = Error = "";
            LastTime = null;
            Calls = Skipped = lastStep = 0;
            watch.Reset();
        }

        internal bool Prepare(string text)
        {
            Reset();
            code = null;
            Source = null;
            try
            {
                code = BasParser.Parse(text);
                Source = text;
                State = ProgramState.Ready;
                return true;
            }
            catch (BasError ex) { State = ProgramState.Error; Error = ex.Message; return false; }
        }

        internal bool Start(long step)
        {
            if (code == null || State == ProgramState.Running) return false;
            Reset();
            nextStep = step + 1;
            State = ProgramState.Running;
            return true;
        }

        internal void Stop()
        {
            if (State == ProgramState.Running || State == ProgramState.Ready) State = ProgramState.Stopped;
        }

        public void ClearConsole() => console.Clear();
        internal void BeginFrame() => frameCalls = 0;

        // First completed step, then every five steps (10 Hz at 0.02 s).
        internal void Publish(Guid run, long step, double time)
        {
            if (State != ProgramState.Running || run != RunId || step < nextStep) return;
            nextStep += 5;
            if (++frameCalls > 8) { Skipped++; return; }
            lastStep = step;
            LastTime = time;
            Calls++;
            writes = operations = 0;
            watch.Restart();
            try { Execute(code); }
            catch (Exception ex)
            {
                State = ProgramState.Error;
                Error = ex is BasError ? ex.Message : "Внутренняя ошибка BAS Script";
            }
            finally { watch.Stop(); }
        }

        void Charge(Node n)
        {
            if (++operations > 500) throw n.Error("Больше 500 операций за вызов");
            if (watch.ElapsedMilliseconds >= 50) throw n.Error("Превышено 50 мс за вызов");
        }

        void Execute(List<Node> block)
        {
            if (block == null) return;
            foreach (var n in block)
            {
                Charge(n);
                object v = Evaluate(n.A);
                switch (n.Op)
                {
                    case "=": locals[(string)n.Value] = v; break;
                    case "if":
                        if (!(v is bool condition)) throw n.Error("Условие должно быть логическим");
                        Execute(condition ? n.Yes : n.No);
                        break;
                    case "set_label":
                        if (!(v is string text) || text.Length > 128) throw n.Error("Нужна подпись до 128 символов");
                        Label = text;
                        break;
                    case "log":
                        if (++writes > 10) throw n.Error("Больше 10 записей за вызов");
                        if (console.Count >= 200) console.Dequeue();
                        console.Enqueue($"#{Calls} · {LastTime:F2} с   " + Convert.ToString(v,CultureInfo.InvariantCulture));
                        break;
                }
            }
        }

        object Sensor(Node n)
        {
            if (!(Evaluate(n.A) is string name) || !channels.TryGetValue(name,out int i))
                throw n.Error("Неизвестный канал выбранного аппарата");
            if (i < 0) throw n.Error("Неоднозначное имя. Используйте @ID датчика");
            var r = readings[i];
            if (n.Op == "sensor_available") return r.Status == SensorStatus.Available;
            if (r.Status != SensorStatus.Available) throw n.Error("Нет данных датчика");
            if (!(Evaluate(n.B) is string field)) throw n.Error("Поле должно быть строкой");
            float? value = field switch
            {
                "x" => r.PositionMetres?.x, "y" => r.PositionMetres?.y, "z" => r.PositionMetres?.z,
                "angle_x" => r.OrientationDegrees?.x, "angle_y" => r.OrientationDegrees?.y,
                "angle_z" => r.OrientationDegrees?.z, "wx" => r.AngularRadiansPerSecond?.x,
                "wy" => r.AngularRadiansPerSecond?.y, "wz" => r.AngularRadiansPerSecond?.z,
                "distance" => r.DistanceMetres, _ => null
            };
            if (!value.HasValue) throw n.Error("Поле недоступно для этого датчика");
            return (double)value.Value;
        }

        object Evaluate(Node n)
        {
            Charge(n);
            switch (n.Op)
            {
                case "$": return n.Value;
                case "var": return locals.TryGetValue((string)n.Value,out var v) ? v :
                    throw n.Error("Переменной ещё не присвоено значение");
                case "true": return true;
                case "false": return false;
                case "time": return LastTime.Value;
                case "step": return (double)lastStep;
                case "sensor_available": case "sensor_value": return Sensor(n);
            }
            object a = Evaluate(n.A), b = n.B == null ? null : Evaluate(n.B);
            if (n.Op == "==" || n.Op == "!=")
            {
                if (a.GetType() != b.GetType()) throw n.Error("Типы не совпадают");
                return Equals(a,b) == (n.Op == "==");
            }
            if (!(a is double x) || b != null && !(b is double)) throw n.Error("Ожидались числа");
            double y = b == null ? 0 : (double)b;
            double result;
            switch (n.Op)
            {
                case "<": return x < y;
                case ">": return x > y;
                case "<=": return x <= y;
                case ">=": return x >= y;
                case "+": result = x+y; break;
                case "-": result = b == null ? -x : x-y; break;
                case "*": result = x*y; break;
                case "/":
                    if (y == 0) throw n.Error("Деление на ноль");
                    result = x/y; break;
                default: throw n.Error("Недопустимая операция");
            }
            if (!double.IsFinite(result)) throw n.Error("Нечисловой результат");
            return result;
        }
    }
}
