using System;
using System.Collections.Generic;
using System.Linq;
using BAS.Domain;
using static BAS.Domain.SimulationState;

namespace BAS.Application
{
    public readonly struct CommandResult
    {
        public bool Success { get; }
        public string Message { get; }
        internal CommandResult(bool success, string message)
        {
            Success = success;
            Message = message;
        }
    }

    public interface ISimulationControl : ISimulationEngine
    {
        CommandResult TryPrepare(Scenario scenario);
        CommandResult Start();
        CommandResult Pause();
        CommandResult Resume();
        CommandResult Stop();
        CommandResult Reset();
        CommandResult Restart();
        CommandResult Step();
        CommandResult SetSpeed(double value);
    }

    public interface IPhysicsEngine : IDisposable
    {
        void Initialize(Scenario configuration, IReadOnlyList<DroneRuntimeState> drones);
        void Step(double seconds);
        void Reset();
    }

    public interface IVirtualPhysics
    {
        void SetCommand(VirtualCommand command);
    }

    public interface IPhysicsDiagnostics
    {
        PhysicsProfile Profile { get; set; }
        IReadOnlyList<string> ContactBeginnings { get; }
    }

    public sealed class SimulationEngine : ISimulationControl, IDisposable
    {
        public string SelectedId { get; private set; }
        public VirtualCommand Command { get; private set; }
        public int InputGeneration { get; private set; }
        public string Blocked => disposed || SelectedId == null || !(physics is IVirtualPhysics) ? "Управление недоступно" :
            Session.Profile != PhysicsProfile.Manual ? "Диагностический профиль" :
            State != Running ? "Ввод доступен только во время выполнения" : "";

        public void ClearInput()
        {
            Command = default;
            InputGeneration++;
        }

        public CommandResult Select(string id)
        {
            if (disposed || ticking || Session == null || string.IsNullOrEmpty(id) || !Session.Drones.Any(d => d.Id == id))
                return Reject("Аппарат недоступен.");
            ClearInput();
            if (SelectedId != id) Algorithm.Bind(Session, id, Readings);
            SelectedId = id;
            Record("Selection", "Выбран аппарат " + id);
            return new CommandResult(true, "");
        }

        public CommandResult Submit(VirtualCommand value)
        {
            if (ticking || Blocked != "" || !value.Valid || value.Run != Session.RunId || value.Id != SelectedId)
                return Reject("Команда заблокирована или устарела.");
            Command = value;
            return new CommandResult(true, "");
        }

        public const int FrameBudget = 64;
        public static readonly IReadOnlyList<double> Speeds = Array.AsReadOnly(new[] { .25, .5, 1, 2, 4 });
        readonly ScenarioValidator validator;
        readonly Func<IPhysicsEngine> createPhysics;
        readonly Func<Scenario, string> validatePlacement;
        readonly SimulationClock clock = new SimulationClock();
        IPhysicsEngine physics;
        SensorSystem sensors;
        public AlgorithmRuntime Algorithm { get; } = new AlgorithmRuntime();
        public bool CanProgram => !disposed && !ticking && SelectedId != null && (State == Ready || Active);
        public bool PrepareProgram(string source) => CanProgram && Algorithm.State != ProgramState.Running && Algorithm.Prepare(source);
        public bool StartProgram() => CanProgram && Algorithm.Start(Session.Steps);
        public void StopProgram() => Algorithm.Stop();
        public IReadOnlyList<SensorReading> Readings => sensors?.Readings ?? Array.Empty<SensorReading>();
        bool disposed, behind, ticking;
        public SimulationSession Session { get; private set; }
        public SimulationState State => Session?.State ?? Idle;
        public bool Active => State == Running || State == Paused;
        public bool CanReset => !disposed && (State == Ready || State == Stopped || State == Faulted);
        public bool CanRestart => !disposed && (State == Ready || State == Stopped || Active);
        public SimulationEventLog Log { get; } = new SimulationEventLog();
        public event Action<SimulationState> StateChanged;
        public event Action SampleInput;
        public void PollInput() => SampleInput?.Invoke();
        public event Action<SimulationSession> BeforeStep;
        public event Action<SimulationSession> AfterStep;

        public SimulationEngine(ScenarioValidator validator, Func<IPhysicsEngine> createPhysics,
            Func<Scenario, string> validatePlacement = null)
        {
            this.validatePlacement = validatePlacement;
            this.validator = validator ?? throw new ArgumentNullException(nameof(validator));
            this.createPhysics = createPhysics ?? throw new ArgumentNullException(nameof(createPhysics));
        }

        void ISimulationEngine.Prepare(Scenario scenario) => TryPrepare(scenario);
        public CommandResult Prepare(Scenario scenario) => TryPrepare(scenario);

        void Record(string kind, string message, EventLevel level = EventLevel.Info) =>
            Log.Add(new SimulationEvent(Session, kind, level, message));

        CommandResult Reject(string message = "Команда недоступна в текущем состоянии.")
        {
            Record("Rejected", message, EventLevel.Warning);
            return new CommandResult(false, message);
        }

        CommandResult Transition(SimulationState state, DroneStatus status, string kind, string message)
        {
            ClearInput();
            if (state == Faulted || state == Stopped)
            {
                Algorithm.Stop();
                sensors?.Close();
            }
            Session.State = state;
            foreach (var drone in Session.Drones) drone.Status = status;
            Record(kind, message, state == Faulted ? EventLevel.Error : EventLevel.Info);
            if (StateChanged != null)
                foreach (Action<SimulationState> listener in StateChanged.GetInvocationList())
                    try { listener(state); }
                    catch (Exception ex) { Record("Observer", ex.Message, EventLevel.Error); }
            return new CommandResult(state != Faulted, message);
        }

        CommandResult Fail(Exception ex)
        {
            if (Session == null)
            {
                Record("Initialization", ex.Message, EventLevel.Error);
                return new CommandResult(false, ex.Message);
            }
            Session.Error = ex.Message;
            Session.StoppedUtc = DateTime.UtcNow;
            Session.Reason = StopReason.Fault;
            return Transition(Faulted, DroneStatus.Faulted, "Fault", "Ошибка ядра: " + ex.Message);
        }

        public CommandResult TryPrepare(Scenario scenario)
        {
            if (disposed || ticking) return Reject();
            if (Active) return Reject("Сначала остановите текущее испытание.");
            return Initialize(scenario, "Prepare", 1);
        }

        CommandResult Initialize(Scenario scenario, string operation, double speed)
        {
            try
            {
                if (operation != "Prepare") scenario = Session.Snapshot();
                var error = validator.Check(scenario).Find(i => i.severity == Severity.Error);
                if (error != null) return Reject(error.field + " — " + error.message);
                var placementError = validatePlacement?.Invoke(scenario);
                if (placementError != null) return Reject(placementError);
                var next = new SimulationSession(scenario, speed);
                if (operation != "Prepare") next.Profile = Session.Profile;
                if (Active) Finish(StopReason.Restart);
                Release();
                Session = next;
                sensors = new SensorSystem(next, clock.Interval, message => Record("Sensor", message, EventLevel.Warning));
                SelectedId = next.Drones.FirstOrDefault()?.Id;
                Algorithm.Bind(next, SelectedId, Readings);
                clock.Reset();
                behind = false;
                Record("Scenario", "Получен сценарий «" + next.Name + "».");
                Record("Session", "Создана сессия " + next.RunId.ToString("N"));
                physics = createPhysics() ?? throw new InvalidOperationException("Физический модуль недоступен.");
                physics.Initialize(next.Snapshot(), next.Drones);
                if (physics is IPhysicsDiagnostics diagnostics)
                {
                    diagnostics.Profile = next.Profile;
                    next.PhysicsReady = true;
                    Record("Physics", "Unity Physics готов. Профиль — " + ProfileName(next.Profile));
                }
                Record("Drones", "Инициализировано БАС: " + next.Drones.Count);
                var ready = Transition(Ready, DroneStatus.Initialized, operation,
                    operation == "Reset" ? "Сброс выполнен." : operation == "Restart" ? "Перезапуск." : "Сценарий готов.");
                return operation == "Restart" ? Start() : ready;
            }
            catch (Exception ex)
            {
                try { Release(); }
                catch (Exception cleanup) { Record("Cleanup", cleanup.Message, EventLevel.Error); }
                return Fail(ex);
            }
        }

        public static string ProfileName(PhysicsProfile profile) => profile switch
        {
            PhysicsProfile.Manual => "Ручное управление (учебное)",
            PhysicsProfile.FreeFall => "Свободное падение",
            PhysicsProfile.Symmetric => "Симметричное воздействие",
            PhysicsProfile.Asymmetric => "Несимметричное воздействие",
            _ => throw new ArgumentOutOfRangeException(nameof(profile))
        };

        public CommandResult SetProfile(PhysicsProfile profile)
        {
            if (disposed || ticking || (State != Ready && State != Paused) ||
                !(physics is IPhysicsDiagnostics diagnostics) || !Enum.IsDefined(typeof(PhysicsProfile), profile))
                return Reject("Выбор профиля доступен до пуска и на паузе.");
            if (profile == PhysicsProfile.Manual && !(physics is IVirtualPhysics)) return Reject("Модуль не поддерживает управление.");
            ClearInput();
            diagnostics.Profile = profile;
            Session.Profile = profile;
            Record("Profile", ProfileName(profile));
            return new CommandResult(true, "");
        }

        public CommandResult Reset() => CanReset && !ticking ? Initialize(null, "Reset", Session.Speed) : Reject();
        public CommandResult Restart() => CanRestart && !ticking ? Initialize(null, "Restart", Session.Speed) : Reject();

        public CommandResult Start()
        {
            if (disposed || State != Ready) return Reject();
            Session.StartedUtc = DateTime.UtcNow;
            return Transition(Running, DroneStatus.Active, "Start", "Испытание запущено.");
        }

        public CommandResult Pause() => !disposed && !ticking && State == Running
            ? Transition(Paused, DroneStatus.Paused, "Pause", "Пауза.") : Reject();
        public CommandResult Resume() => !disposed && !ticking && State == Paused
            ? Transition(Running, DroneStatus.Active, "Resume", "Выполнение продолжено.") : Reject();
        public CommandResult Stop() => !disposed && !ticking && Active ? Finish(StopReason.User) : Reject();

        CommandResult Finish(StopReason reason)
        {
            Session.StoppedUtc = DateTime.UtcNow;
            Session.Reason = reason;
            return Transition(Stopped, DroneStatus.Stopped, "Stop", reason == StopReason.TimeLimitReached
                ? "Достигнут предел времени испытания." : "Испытание остановлено.");
        }

        public CommandResult SetSpeed(double value)
        {
            if (disposed || !(Active || State == Ready)) return Reject();
            if (!Speeds.Contains(value))
                return Reject("Недопустимая скорость.");
            Session.Speed = value;
            string message = $"Скорость {value}×.";
            Record("Speed", message);
            return new CommandResult(true, message);
        }

        public CommandResult Step()
        {
            if (disposed || ticking || State != Paused) return Reject();
            Algorithm.BeginFrame();
            return Tick(true);
        }

        CommandResult Tick(bool manual)
        {
            ticking = true;
            try
            {
                BeforeStep?.Invoke(Session);
                if (disposed) return Reject();
                if (physics is IVirtualPhysics adapter)
                    adapter.SetCommand(manual || Blocked != "" ? default : Command);
                physics.Step(clock.Interval);
                clock.Commit(manual);
                Session.Steps = clock.Steps;
                Session.Seconds = clock.Seconds;
                if (physics is IPhysicsDiagnostics diagnostics)
                {
                    var contacts = diagnostics.ContactBeginnings;
                    for (int i = 0; i < contacts.Count; i++) Record("Contact", contacts[i]);
                }
                sensors.Publish(Session);
                Algorithm.Publish(Session.RunId, Session.Steps, Session.Seconds);
                AfterStep?.Invoke(Session);
                if (!disposed && Session.Seconds >= Session.Duration) return Finish(StopReason.TimeLimitReached);
                return new CommandResult(true, "");
            }
            catch (Exception ex) { return Fail(ex); }
            finally { ticking = false; }
        }

        public CommandResult Advance(double elapsed)
        {
            if (disposed || ticking || State != Running) return Reject();
            Algorithm.BeginFrame();
            if (!clock.Accumulate(elapsed * Session.Speed)) return Reject("Некорректный интервал времени.");
            for (int i = 0; i < FrameBudget && clock.Due; i++)
            {
                var result = Tick(false);
                if (!result.Success || State != Running) return result;
            }
            if (clock.Due && !behind)
                Record("Backlog", "Превышен бюджет кадра. Остаток времени перенесён.", EventLevel.Warning);
            behind = clock.Due;
            return new CommandResult(true, "");
        }

        void Release()
        {
            Algorithm.Stop();
            sensors?.Close();
            var previous = physics;
            physics = null;
            if (previous == null) return;
            try { previous.Reset(); }
            finally
            {
                if (Session != null) Session.PhysicsReady = false;
                previous.Dispose();
                Record("Release", "Физические ресурсы сессии освобождены.");
            }
        }

        internal void Deactivate()
        {
            if (disposed || physics == null) return;
            try
            {
                Release();
                if (Active || State == Ready) Finish(StopReason.Disposed);
            }
            catch (Exception ex) { Fail(ex); }
        }

        public void Dispose()
        {
            if (disposed) return;
            ClearInput();
            disposed = true;
            if (Active) Finish(StopReason.Disposed);
            try { Release(); }
            catch (Exception ex) { Fail(ex); }
            SampleInput = null;
            StateChanged = null;
            BeforeStep = null;
            AfterStep = null;
        }
    }
}
