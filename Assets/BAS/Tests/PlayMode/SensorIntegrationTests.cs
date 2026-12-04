using System.Collections;
using BAS.Application;
using BAS.Domain;
using BAS.Infrastructure;
using BAS.Presentation;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace BAS.Tests
{
    public class SensorIntegrationTests
    {
        UnityEngine.GameObject host;
        PanelSettings settings;
        SimulationEngine engine;
        UnityPhysicsEngine physics;
        Scenario scenario;
        [SetUp] public void Setup()
        {
            scenario = DemoScenario.Create(ScenarioStorage.DemoFile);
            scenario.drones[0].sensors[0].parameter = 0;
            engine = new SimulationEngine(new ScenarioValidator((id,file)=>true),()=>physics=new UnityPhysicsEngine());
        }
        [UnityTearDown] public IEnumerator Cleanup()
        {
            engine.Dispose();
            if (host) UnityEngine.Object.Destroy(host);
            if (settings) UnityEngine.Object.Destroy(settings);
            yield return null;
            yield return null;
        }

        [Test] public void PublishedPhysicsAndLifecycle()
        {
            Assert.True(engine.Prepare(scenario).Success);
            engine.Start();
            engine.SetSpeed(4);
            engine.Advance(.025);
            var r = engine.Readings[0];
            Assert.AreEqual(5,physics.SimulationCount);
            Assert.AreEqual(5,r.Step);
            Assert.AreEqual(engine.Session.RunId,r.RunId);
            Assert.AreEqual(engine.Session.Seconds,r.Seconds);
            Assert.AreEqual(engine.Session.Drones[0].Position,r.PositionMetres.Value);
            Assert.Less(r.PositionMetres.Value.y,scenario.drones[0].start.y);
            engine.Pause();
            engine.Advance(1);
            engine.Step();
            Assert.AreEqual(6,physics.SimulationCount);
            Assert.AreEqual(r,engine.Readings[0]);
            engine.Stop();
            Assert.AreEqual(r,engine.Readings[0]);
            engine.Reset();
            Assert.IsNull(engine.Readings[0].Step);
            engine.Restart();
            Assert.AreNotEqual(r.RunId,engine.Readings[0].RunId);
        }

        [TestCase(true)] [TestCase(false)]
        public void PanelSelection(bool disabled)
        {
            var second = new DroneConfig { start = new Coordinates { x=3,y=5 } };
            second.algorithm.file = ScenarioStorage.DemoFile;
            if(disabled) second.sensors.Add(new SensorConfig { name="GPS", enabled=false });
            scenario.drones.Add(second);
            Assert.True(engine.Prepare(scenario).Success);
            host = new UnityEngine.GameObject("Sensor panel test");
            host.SetActive(false);
            var document = host.AddComponent<UIDocument>();
            settings = UnityEngine.ScriptableObject.CreateInstance<PanelSettings>();
            document.panelSettings = settings;
            host.SetActive(true);
            var root = document.rootVisualElement;
            using var panel = new SimulationPanel(root,new VisualElement(),engine,()=>{});
            var view = root.Q<Foldout>("sensor-panel");
            Assert.AreEqual(2,view.childCount);
            root.Q<DropdownField>("body").index=1;
            Assert.AreEqual(second.id,engine.SelectedId);
            Assert.AreEqual(1,view.childCount);
            if(disabled) StringAssert.Contains("Отключён",view.Q<Label>("sensor-"+second.sensors[0].id).text);
            else StringAssert.Contains("не настроены",view[0].Q<Label>()?.text ?? ((Label)view[0]).text);
        }
    }
}
