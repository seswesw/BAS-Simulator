using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BAS.Application;
using BAS.Domain;
using BAS.Infrastructure;
using NUnit.Framework;
using static BAS.Domain.SimulationState;

namespace BAS.Tests
{
    public class SimulationTests
    {
        sealed class Probe : IPhysicsEngine
        {
            public int Steps, Resets, Disposals;
            public bool Fail, FailInit;
            public double Delta;
            public void Initialize(Scenario configuration, IReadOnlyList<DroneRuntimeState> drones)
            {
                configuration.name = "Копия для модуля";
                if (FailInit) throw new InvalidOperationException("Ошибка инициализации");
            }
            public void Step(double seconds)
            {
                if (Fail) throw new InvalidOperationException("Сбой модуля");
                Steps++;
                Delta = seconds;
            }
            public void Reset() => Resets++;
            public void Dispose() => Disposals++;
        }

        SimulationEngine engine;
        Scenario scenario;
        ScenarioValidator validator;
        SimulationSession Session => engine.Session;

        [SetUp] public void SetUp()
        {
            scenario = DemoScenario.Create(ScenarioStorage.DemoFile);
            validator = new ScenarioValidator((id,file) => file == ScenarioStorage.DemoFile);
            engine = new SimulationEngine(validator, () => new NullPhysicsEngine());
        }
        [TearDown] public void TearDown() => engine.Dispose();

        void Prepare() => Assert.IsTrue(engine.Prepare(scenario).Success);
        void Run() { Prepare(); Assert.IsTrue(engine.Start().Success); }

        [Test] public void IdleInitially()
        {
            Assert.AreEqual(Idle, engine.State);
            Assert.IsNull(Session);
        }
        [Test] public void ReadyWithoutAutostart()
        {
            Prepare();
            Assert.AreEqual(Ready, engine.State);
            Assert.IsNull(Session.StartedUtc);
            Assert.AreEqual(0, Session.Steps);
            Assert.AreEqual(1, Session.Speed);
        }
        [Test] public void NullRejected() => Assert.IsFalse(engine.Prepare(null).Success);
        [Test] public void InvalidPreservesReady()
        {
            Prepare();
            var previous = Session;
            scenario.name = "";
            Assert.IsFalse(engine.Prepare(scenario).Success);
            Assert.AreSame(previous, Session);
        }
        [Test] public void Identities()
        {
            Prepare();
            Assert.AreEqual(scenario.id, Session.ScenarioId);
            Assert.AreNotEqual(Guid.Parse(scenario.id), Session.RunId);
            var id = Session.RunId;
            Prepare();
            Assert.AreNotEqual(id, Session.RunId);
        }
        [Test] public void FullSnapshot()
        {
            Prepare();
            scenario.drones[0].sensors.Clear();
            scenario.route.Clear();
            scenario.criteria.duration = 1;
            Session.Snapshot().drones.Clear();
            var snapshot = Session.Snapshot();
            Assert.AreEqual(2, snapshot.drones[0].sensors.Count);
            Assert.AreEqual(4, snapshot.route.Count);
            Assert.AreEqual(300, snapshot.criteria.duration);
        }
        [Test] public void OneDrone()
        {
            Prepare();
            Assert.AreEqual(1, Session.Drones.Count);
            var d = Session.Drones[0];
            Assert.AreEqual(default(Coordinates), d.LinearVelocity);
            Assert.AreEqual(default(Coordinates), d.AngularVelocity);
            Assert.AreEqual(default(Coordinates), d.Orientation);
        }
        [Test] public void SeveralDrones()
        {
            var second = new DroneConfig();
            second.algorithm.file = ScenarioStorage.DemoFile;
            scenario.drones.Add(second);
            Prepare();
            CollectionAssert.AreEqual(scenario.drones.Select(d=>d.id), Session.Drones.Select(d=>d.Id));
            Assert.AreNotSame(Session.Drones[0], Session.Drones[1]);
        }
        [Test] public void InitialPosition()
        {
            scenario.drones[0].start = new Coordinates { x = 1, y = 2, z = 3 };
            Prepare();
            var d = Session.Drones[0];
            Assert.AreEqual(scenario.drones[0].start, d.InitialPosition);
            Assert.AreEqual(d.InitialPosition, d.Position);
            Assert.AreEqual(scenario.drones[0].id, d.Id);
        }
        [Test] public void StartReady() { Run(); Assert.AreEqual(Running, engine.State); Assert.NotNull(Session.StartedUtc); }
        [Test] public void StartIdle() => Assert.IsFalse(engine.Start().Success);
        [Test] public void StartTwice() { Run(); Assert.IsFalse(engine.Start().Success); }
        [Test] public void PauseOnce()
        {
            Run(); engine.Pause();
            Assert.AreEqual(Paused, engine.State);
            Assert.IsFalse(engine.Pause().Success);
        }
        [Test] public void PauseFreezesTime()
        {
            Run(); engine.Pause(); engine.Advance(500);
            Assert.AreEqual(0, Session.Seconds);
            engine.Resume(); engine.Advance(0);
            Assert.AreEqual(0, Session.Steps);
        }
        [Test] public void ResumeWorks()
        {
            Run(); engine.Pause(); engine.Resume(); engine.Advance(.1);
            Assert.AreEqual(Running, engine.State);
            Assert.AreEqual(5, Session.Steps);
        }
        [Test] public void StopPreservesState()
        {
            Run(); engine.Advance(1); engine.Pause(); engine.Stop();
            Assert.AreEqual(Stopped, engine.State);
            Assert.AreEqual(StopReason.User, Session.Reason);
            Assert.IsNotNull(Session.StoppedUtc);
            Assert.AreEqual(50, Session.Steps);
            Assert.IsFalse(engine.Start().Success);
        }
        [Test] public void ResetClearsRemainder()
        {
            Run(); engine.Advance(.039); engine.Stop(); engine.Reset();
            Assert.AreEqual(Ready, engine.State);
            Assert.AreEqual(0, Session.Seconds);
            engine.Start(); engine.Advance(.001);
            Assert.AreEqual(0, Session.Steps);
        }
        [Test] public void ResetRecreatesDrones()
        {
            Prepare(); var original = Session.Drones[0];
            scenario.drones[0].start.y = 22;
            engine.Reset();
            Assert.AreNotSame(original, Session.Drones[0]);
            Assert.AreEqual(original.InitialPosition, Session.Drones[0].Position);
        }
        [Test] public void RestartReplacesActive()
        {
            Run(); engine.SetSpeed(2); engine.Advance(.1);
            var old = Session;
            engine.Restart();
            Assert.AreEqual(Stopped, old.State);
            Assert.AreNotEqual(old.RunId, Session.RunId);
            Assert.AreEqual(Running, engine.State);
            Assert.AreEqual(0, Session.Steps);
            Assert.AreEqual(2, Session.Speed);
        }
        [Test] public void FixedStep()
        {
            Run(); engine.Advance(.019); Assert.AreEqual(0, Session.Steps);
            engine.Advance(.001); Assert.AreEqual(.02, Session.Seconds);
        }
        [Test] public void FramePartition()
        {
            Run(); engine.Advance(1);
            long expected = Session.Steps;
            engine.Restart();
            for (int i = 0; i < 60; i++) engine.Advance(1d/60);
            Assert.AreEqual(expected, Session.Steps);
        }
        [TestCase(.25, 5)] [TestCase(.5, 10)] [TestCase(1, 20)] [TestCase(2, 40)] [TestCase(4, 80)]
        public void Speed(double speed, int count)
        {
            Prepare(); Assert.IsTrue(engine.SetSpeed(speed).Success); engine.Start();
            engine.Advance(.2); engine.Advance(.2);
            Assert.AreEqual(count, Session.Steps);
            engine.Stop(); engine.Reset(); Assert.AreEqual(speed, Session.Speed);
        }
        [TestCase(-1d)] [TestCase(0d)] [TestCase(3d)] [TestCase(double.NaN)] [TestCase(double.PositiveInfinity)]
        public void InvalidSpeed(double value)
        {
            Run(); Assert.IsFalse(engine.SetSpeed(value).Success);
            Assert.AreEqual(1, Session.Speed);
        }
        [Test] public void ManualStepDoesNotDuplicate()
        {
            Run(); engine.Advance(.01); engine.Pause(); engine.SetSpeed(4); engine.Step();
            Assert.AreEqual(.02, Session.Seconds);
            Assert.AreEqual(Paused, engine.State);
            engine.Resume(); engine.Advance(.0025);
            Assert.AreEqual(2, Session.Steps);
        }
        [Test] public void StepForbiddenWhileRunning() { Run(); Assert.IsFalse(engine.Step().Success); }
        [Test] public void BudgetCarriesBacklog()
        {
            Run(); engine.Advance(2);
            Assert.AreEqual(SimulationEngine.FrameBudget, Session.Steps);
            Assert.IsTrue(engine.Log.Events.Any(e=>e.Kind=="Backlog"));
            engine.Advance(0); Assert.AreEqual(100, Session.Steps);
        }
        [TestCase(.021f, 2)] [TestCase(.1f, 5)] [TestCase(.001f, 1)]
        public void TimeLimit(float limit, int steps)
        {
            scenario.criteria.duration = limit;
            Run(); engine.Advance(1);
            Assert.AreEqual(Stopped, engine.State);
            Assert.AreEqual(steps, Session.Steps);
            Assert.AreEqual(StopReason.TimeLimitReached, Session.Reason);
        }
        [Test] public void ManualLimit()
        {
            scenario.criteria.duration = .02f;
            Run(); engine.Pause(); engine.Step();
            Assert.AreEqual(Stopped, engine.State);
            Assert.AreEqual(1, Session.Steps);
        }
        [Test] public void NoMotion()
        {
            scenario.drones[0].start.y = 5;
            Run(); engine.Advance(1);
            Assert.AreEqual(5, Session.Drones[0].Position.y);
        }
        [Test] public void PhysicalContract()
        {
            var probe = new Probe();
            using var subject = new SimulationEngine(validator, () => probe);
            subject.Prepare(scenario); subject.Start(); subject.Advance(.06);
            Assert.AreEqual(3, probe.Steps); Assert.AreEqual(.02, probe.Delta);
            subject.Dispose();
            Assert.AreEqual(1, probe.Disposals); Assert.AreEqual(1, probe.Resets);
            Assert.AreEqual(StopReason.Disposed, subject.Session.Reason);
        }
        [Test] public void FailureAndRecovery()
        {
            bool fail = true;
            using var subject = new SimulationEngine(validator, () => new Probe { Fail = fail });
            subject.Prepare(scenario); subject.Start();
            Assert.IsFalse(subject.Advance(.2).Success);
            Assert.AreEqual(Faulted, subject.State);
            Assert.AreEqual(0, subject.Session.Steps);
            Assert.IsFalse(subject.Advance(.2).Success);
            Assert.IsTrue(subject.Log.Events.Any(e => e.Level == EventLevel.Error));
            fail = false;
            Assert.IsTrue(subject.Reset().Success);
            Assert.AreEqual(Ready, subject.State);
        }
        [Test] public void FaultDuringInitialization()
        {
            using var subject = new SimulationEngine(validator, () => new Probe { FailInit = true });
            Assert.IsFalse(subject.Prepare(scenario).Success);
            Assert.AreEqual(Faulted, subject.State);
            Assert.IsNotEmpty(subject.Session.Error);
        }
        [Test] public void NotificationsAndLog()
        {
            var states = new List<SimulationState>();
            engine.StateChanged += states.Add;
            Run(); long revision = engine.Log.Revision;
            engine.Advance(1); Assert.AreEqual(revision, engine.Log.Revision);
            engine.Pause(); engine.Resume(); engine.Stop();
            CollectionAssert.AreEqual(new[]{Ready,Running,Paused,Running,Stopped}, states);
            Assert.IsTrue(engine.Log.Events.All(e=>e.RunId==Session.RunId && e.Utc.Kind==DateTimeKind.Utc));
        }
        [Test] public void BoundedLog()
        {
            Prepare();
            for (int i=0; i<1100; i++) engine.SetSpeed(1);
            Assert.AreEqual(SimulationEventLog.Capacity, engine.Log.Events.Count);
        }
        [Test] public void NoActiveReplacement()
        {
            Run(); var old = Session;
            Assert.IsFalse(engine.Prepare(scenario).Success);
            Assert.IsFalse(engine.Reset().Success);
            engine.Pause();
            Assert.IsFalse(engine.Prepare(scenario).Success);
            Assert.AreSame(old, Session);
            engine.Stop(); Prepare(); Assert.AreNotSame(old, Session);
        }
        [Test] public void OriginalContractAndManagerProtectActiveSession()
        {
            ISimulationEngine original = engine;
            original.Prepare(scenario);
            Assert.AreEqual(Ready, engine.State);
            var manager = new ScenarioManager(null, validator, engine, scenario);
            engine.Start();
            var first = Session;
            manager.New();
            Assert.IsNotEmpty(manager.Prepare());
            var other = DemoScenario.Create(ScenarioStorage.DemoFile);
            var second = new ScenarioManager(null, validator, engine, other);
            Assert.IsTrue(second.Prepare().Any(i => i.field == "Симуляция"));
            Assert.AreSame(first, Session);
            engine.Stop();
            Assert.IsEmpty(second.Prepare());
            Assert.AreEqual(other.id, Session.ScenarioId);
        }
        [Test] public void CallbackCannotRunNestedStep()
        {
            Run();
            engine.Pause();
            CommandResult nested = default;
            engine.BeforeStep += session => nested = engine.Step();
            Assert.IsTrue(engine.Step().Success);
            Assert.IsFalse(nested.Success);
            Assert.AreEqual(1, Session.Steps);
        }
        [Test] public void SavedScenarioCanBePreparedAgain()
        {
            string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var storage = new ScenarioStorage(root, Path.GetFullPath("Assets/StreamingAssets/Demo"));
                var manager = new ScenarioManager(storage, new ScenarioValidator(storage.Available), engine, scenario);
                scenario.drones[0].start.y = 7;
                scenario.criteria.duration = .05f;
                manager.Save();
                manager.New();
                manager.Open(scenario.id);
                Assert.IsEmpty(manager.Prepare());
                Assert.AreEqual(7, Session.Drones[0].Position.y);
                engine.Start();
                engine.Advance(.2);
                Assert.AreEqual(StopReason.TimeLimitReached, Session.Reason);
                Assert.AreEqual(3, Session.Steps);
            }
            finally { Directory.Delete(root, true); }
        }
        [TestCase(double.NaN)] [TestCase(double.PositiveInfinity)] [TestCase(-1d)]
        public void InvalidTime(double delta)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationClock(delta));
            Run(); Assert.IsFalse(engine.Advance(delta).Success); Assert.AreEqual(0, Session.Steps);
        }
        [Test] public void LegacyJsonFromVersionOne()
        {
            string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            const string id = "0ed92defdd8842178619cb0998ddc1a5";
            var dir = Directory.CreateDirectory(Path.Combine(root, id));
            try
            {
                File.Copy("Assets/BAS/Tests/EditMode/ScenarioV1.json", Path.Combine(dir.FullName, "scenario.json"));
                var storage = new ScenarioStorage(root, Path.GetFullPath("Assets/StreamingAssets/Demo"));
                var loaded = storage.Load(id);
                Assert.AreEqual(1, loaded.formatVersion);
                Assert.IsTrue(engine.Prepare(loaded).Success);
                Assert.AreEqual(4, Session.Snapshot().route.Count);
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
