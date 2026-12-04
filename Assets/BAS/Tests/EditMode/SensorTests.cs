using System;
using BAS.Application;
using BAS.Domain;
using BAS.Infrastructure;
using BAS.Presentation;
using NUnit.Framework;

namespace BAS.Tests
{
    public class SensorTests
    {
        Scenario s;
        SimulationEngine e;
        DroneConfig D => s.drones[0];
        SensorConfig Add(SensorType type, float hz, float parameter = 0)
        {
            var c = new SensorConfig { name = type.ToString(), type = type, hz = hz, parameter = parameter };
            D.sensors.Add(c);
            return c;
        }
        [SetUp] public void Setup()
        {
            s = DemoScenario.Create(ScenarioStorage.DemoFile);
            D.sensors.Clear();
            e = new SimulationEngine(new ScenarioValidator((id,file) => true), () => new NullPhysicsEngine());
        }
        void Run()
        {
            var result = e.Prepare(s);
            Assert.True(result.Success, result.Message);
            e.Start();
        }
        [TearDown] public void End() => e.Dispose();

        [TestCase(7,7)] [TestCase(10,10)] [TestCase(120,50)] [TestCase(2.5f,2)]
        public void Schedule(float hz, int count)
        {
            Add(SensorType.GPS,hz);
            Run();
            Assert.IsNull(e.Readings[0].Seconds);
            e.Advance(1);
            var r = e.Readings[0];
            Assert.AreEqual(count,r.Sequence);
            Assert.AreEqual(Math.Min(50,hz),r.EffectiveHz);
            e.Restart();
            for (int i=0;i<100;i++) e.Advance(.01);
            Assert.AreEqual(r.Step,e.Readings[0].Step);
            Assert.AreEqual(count,e.Readings[0].Sequence);
            Assert.AreNotEqual(r.RunId,e.Readings[0].RunId);
        }

        [Test] public void EmptyDisabledCamera()
        {
            Run();
            Assert.IsEmpty(e.Readings);
            e.Stop();
            Add(SensorType.IMU,0).enabled = false;
            Add(SensorType.Камера,30,80);
            Run();
            e.Advance(1);
            Assert.AreEqual(SensorStatus.Disabled,e.Readings[0].Status);
            Assert.AreEqual(SensorStatus.Unavailable,e.Readings[1].Status);
            Assert.IsNull(e.Readings[1].Step);
            StringAssert.Contains("80",SensorDiagnosticPanel.Format(e.Readings[1]));
        }

        [Test] public void IndependentAndRepeatable()
        {
            Add(SensorType.GPS,10);
            Add(SensorType.GPS,10,1);
            Run();
            D.sensors.Clear();
            e.Advance(.08);
            Assert.AreEqual(SensorStatus.Waiting,e.Readings[0].Status);
            e.Pause();
            e.Step();
            var p = e.Readings[1].PositionMetres.Value;
            var a = e.Session.Drones[0].Position;
            Assert.AreEqual(a,e.Readings[0].PositionMetres.Value);
            Assert.AreNotEqual(p,a);
            Assert.LessOrEqual(Math.Pow(p.x-a.x,2)+Math.Pow(p.y-a.y,2)+Math.Pow(p.z-a.z,2),1);
            Assert.AreEqual(2,e.Session.Snapshot().drones[0].sensors.Count);
            e.Restart();
            e.Advance(.1);
            Assert.AreEqual(p,e.Readings[1].PositionMetres.Value);
        }

        [TestCase(0,0,true)] [TestCase(50,5,true)] [TestCase(51,5,false)] [TestCase(0,6,false)]
        public void Floor(float x,float y,bool valid)
        {
            Add(SensorType.Дальномер,50,5);
            Run();
            typeof(DroneRuntimeState).GetProperty("Position").SetValue(e.Session.Drones[0],new Coordinates{x=x,y=y});
            e.Advance(.02);
            Assert.AreEqual(valid,e.Readings[0].DistanceMetres.HasValue);
            if(valid) Assert.AreEqual(y,e.Readings[0].DistanceMetres.Value);
        }

        [Test] public void IsolatedErrorAndOldRun()
        {
            var c = Add(SensorType.GPS,50);
            Add(SensorType.IMU,50);
            Run();
            var registry = new SensorSystem(e.Session,.02);
            typeof(DroneRuntimeState).GetProperty("Position").SetValue(e.Session.Drones[0],new Coordinates{x=float.NaN});
            var revision = e.Log.Revision;
            e.Advance(1);
            Assert.AreEqual(revision+1,e.Log.Revision);
            Assert.AreEqual(SensorStatus.Error,e.Readings[0].Status);
            Assert.IsNull(e.Readings[0].PositionMetres);
            Assert.AreEqual(50,e.Readings[1].Sequence);
            StringAssert.Contains("рад/с",SensorDiagnosticPanel.Format(e.Readings[1]));
            e.Restart();
            e.Advance(.02);
            registry.Publish(e.Session);
            Assert.Zero(registry.Get(D.id,c.id).Sequence);
        }
    }
}
