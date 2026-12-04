using System;
using System.Collections.Generic;
using BAS.Application;
using BAS.Domain;
using BAS.Infrastructure;
using BAS.Presentation;
using NUnit.Framework;

namespace BAS.Tests
{
    public class VirtualControlTests
    {
        sealed class Probe : IPhysicsEngine, IVirtualPhysics, IPhysicsDiagnostics
        {
            public PhysicsProfile Profile { get; set; }
            public IReadOnlyList<string> ContactBeginnings => Array.Empty<string>();
            public readonly List<VirtualCommand> Frames = new List<VirtualCommand>();
            public void Initialize(Scenario s, IReadOnlyList<DroneRuntimeState> d) { }
            public void SetCommand(VirtualCommand value) => Frames.Add(value);
            public void Step(double dt) { }
            public void Reset() { }
            public void Dispose() { }
        }

        SimulationEngine engine;
        Probe probe;
        VirtualCommand Input => new VirtualCommand(engine.Session.RunId, engine.SelectedId, 1, 0, 1, 0);

        [SetUp] public void Setup()
        {
            engine = new SimulationEngine(new ScenarioValidator((id,file) => true), () => probe = new Probe());
            Assert.True(engine.Prepare(DemoScenario.Create(ScenarioStorage.DemoFile)).Success);
            Assert.True(engine.Command.Neutral);
            Assert.True(engine.SetProfile(PhysicsProfile.Manual).Success);
        }
        [TearDown] public void Cleanup() => engine.Dispose();

        [Test] public void HeldUntilRelease()
        {
            int blocked = 1;
            Assert.Zero(ManualControlPanel.Filter(1, 1, false, ref blocked, 0));
            Assert.Zero(ManualControlPanel.Filter(0, 0, false, ref blocked, 0));
            Assert.AreEqual(1, ManualControlPanel.Filter(1, 1, false, ref blocked, 0));
            Assert.Zero(ManualControlPanel.Filter(1, 0, true, ref blocked, 1));
            Assert.Zero(ManualControlPanel.Filter(1, 0, false, ref blocked, 0));
        }

        [Test] public void MergeAndLimit()
        {
            Assert.True(ManualControlPanel.Combine(Input.Run, Input.Id, 85, 170).Neutral);
            Assert.AreEqual(1, ManualControlPanel.Combine(Input.Run, Input.Id, 1, 1).Z);
            Assert.AreEqual(1, Input.X*Input.X + Input.Z*Input.Z, .00001);
            var c = new VirtualCommand(Input.Run, Input.Id, 0, 5, 0, -3);
            Assert.AreEqual(1, c.Y);
            Assert.AreEqual(-1, c.Turn);
        }

        [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)] [TestCase(float.NegativeInfinity)]
        public void InvalidNumbers(float value)
        {
            engine.Start();
            Assert.False(engine.Submit(new VirtualCommand(Input.Run, Input.Id, value, 0, 0, 0)).Success);
            Assert.False(engine.Submit(new VirtualCommand(Input.Run, Input.Id, 0, value, 0, 0)).Success);
            Assert.True(engine.Command.Neutral);
        }

        [Test] public void StaleOrUnknown()
        {
            engine.Start();
            var old = Input;
            Assert.False(engine.Select("missing").Success);
            Assert.False(engine.Submit(new VirtualCommand(old.Run, "missing", 1,0,0,0)).Success);
            engine.Submit(old);
            engine.Restart();
            Assert.True(engine.Command.Neutral);
            Assert.False(engine.Submit(old).Success);
            engine.Submit(Input);
            engine.Stop();
            Assert.True(engine.Command.Neutral);
            engine.Reset();
            Assert.AreNotEqual(old.Run, Input.Run);
            Assert.True(engine.Command.Neutral);
        }

        [Test] public void OnlyAtStep()
        {
            Assert.False(engine.Submit(Input).Success);
            Assert.IsNotEmpty(engine.Blocked);
            engine.Start();
            Assert.True(engine.Submit(Input).Success);
            engine.Advance(.01);
            Assert.IsEmpty(probe.Frames);
            engine.Advance(.03);
            Assert.AreEqual(2, probe.Frames.Count);
            Assert.AreEqual(Input.Id, probe.Frames[1].Id);
            engine.Pause();
            Assert.True(engine.Command.Neutral);
            engine.Step();
            Assert.True(probe.Frames[2].Neutral);
            engine.Resume();
            Assert.True(engine.Command.Neutral);
        }

        [Test] public void ProfileAndSnapshot()
        {
            engine.Start();
            engine.Submit(Input);
            Assert.False(engine.SetProfile(PhysicsProfile.FreeFall).Success);
            engine.Pause();
            engine.SetProfile(PhysicsProfile.Symmetric);
            engine.Resume();
            Assert.False(engine.Submit(Input).Success);
            StringAssert.Contains("профиль", engine.Blocked);
            var saved = engine.Session.Snapshot();
            engine.Stop();
            engine.Prepare(saved);
            Assert.AreEqual(PhysicsProfile.FreeFall, engine.Session.Profile);
            Assert.AreEqual(saved.drones[0].id, engine.SelectedId);
        }

        [TestCase(true)] [TestCase(false)]
        public void Termination(bool fault)
        {
            engine.Start();
            engine.Submit(Input);
            if (fault)
            {
                engine.BeforeStep += _ => throw new InvalidOperationException();
                engine.Advance(.02);
                Assert.AreEqual(SimulationState.Faulted, engine.State);
            }
            else engine.Dispose();
            Assert.True(engine.Command.Neutral);
        }
    }
}
