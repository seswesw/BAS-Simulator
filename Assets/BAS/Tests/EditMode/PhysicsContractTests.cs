using System;
using System.Collections.Generic;
using BAS.Application;
using BAS.Domain;
using BAS.Infrastructure;
using NUnit.Framework;

namespace BAS.Tests
{
    public class PhysicsContractTests
    {
        static Scenario Demo() => DemoScenario.Create(ScenarioStorage.DemoFile);

        [Test] public void UnknownModelIsRejected()
        {
            var s = Demo();
            s.drones[0].model = "Unknown";
            StringAssert.Contains("модель", UnityPhysicsEngine.Validate(s));
        }

        [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)] [TestCase(-1f)] [TestCase(0f)]
        public void InvalidMass(float mass)
        {
            var s = Demo();
            s.drones[0].mass = mass;
            Assert.IsNotNull(UnityPhysicsEngine.Validate(s));
        }

        [Test] public void CheckFootprintAndFloor()
        {
            var s = Demo();
            s.drones[0].start = default;
            Assert.IsNull(UnityPhysicsEngine.Validate(s));
            s.drones[0].start.y = -.1f;
            Assert.IsNotNull(UnityPhysicsEngine.Validate(s));
            s.drones[0].start = new Coordinates { x = 50 };
            Assert.IsNotNull(UnityPhysicsEngine.Validate(s));
            s.drones[0].start.x = float.NaN;
            Assert.IsNotNull(UnityPhysicsEngine.Validate(s));
        }

        [Test] public void DistinctBodiesMustFit()
        {
            var s = Demo();
            var other = new DroneConfig { start = s.drones[0].start, model = Catalog.Models[1] };
            s.drones.Add(other);
            StringAssert.Contains("Пересекаются", UnityPhysicsEngine.Validate(s));
            other.start.x = 2;
            Assert.IsNull(UnityPhysicsEngine.Validate(s));
        }

        sealed class Counter : IPhysicsEngine
        {
            public int Calls;
            public void Initialize(Scenario config, IReadOnlyList<DroneRuntimeState> drones) { }
            public void Step(double seconds)
            {
                if (seconds != .02) throw new InvalidOperationException("Неверный шаг");
                Calls++;
            }
            public void Reset() { }
            public void Dispose() { }
        }

        [Test] public void OneCallPerStepIncludingManual()
        {
            var probe = new Counter();
            using var engine = new SimulationEngine(new ScenarioValidator((id, file) => true), () => probe);
            var observed = new List<long>();
            engine.AfterStep += s => observed.Add(s.Steps);
            engine.Prepare(Demo());
            engine.Start();
            engine.Advance(.06);
            engine.Pause();
            engine.Step();
            Assert.AreEqual(4, probe.Calls);
            CollectionAssert.AreEqual(new long[] { 1, 2, 3, 4 }, observed);
            Assert.IsFalse(engine.SetProfile(PhysicsProfile.Symmetric).Success);
        }
    }
}
