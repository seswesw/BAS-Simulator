using System.Collections;
using BAS.Application;
using BAS.Domain;
using BAS.Infrastructure;
using BAS.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace BAS.Tests
{
    public class ManualControlIntegrationTests
    {
        SimulationEngine engine;
        UnityPhysicsEngine physics;
        Scenario config;
        readonly ScenarioValidator validator = new ScenarioValidator((id,file) => true);
        VirtualCommand Input => new VirtualCommand(engine.Session.RunId, engine.SelectedId, 1, 1, 0, 1);

        [SetUp] public void Setup()
        {
            config = DemoScenario.Create(ScenarioStorage.DemoFile);
            engine = new SimulationEngine(validator, () => physics = new UnityPhysicsEngine(), UnityPhysicsEngine.Validate);
        }

        void Run()
        {
            var result = engine.Prepare(config);
            Assert.True(result.Success, result.Message);
            Assert.True(engine.SetProfile(PhysicsProfile.Manual).Success);
            Assert.True(engine.Start().Success);
            Assert.True(engine.Submit(Input).Success);
        }

        [UnityTearDown] public IEnumerator Cleanup()
        {
            engine.Dispose();
            yield return null;
            yield return null;
        }

        [Test] public void SelectedBodyOnly()
        {
            var second = new DroneConfig { start = new Coordinates { x = 3, y = 5 } };
            second.algorithm.file = ScenarioStorage.DemoFile;
            config.drones.Add(second);
            Run();
            var d = engine.Session.Drones;
            Assert.AreEqual(0, d[0].LinearVelocity.x);
            engine.SetSpeed(4);
            engine.Advance(.02);
            Assert.AreEqual(4, physics.SimulationCount);
            Assert.Greater(d[0].LinearVelocity.x, 0);
            Assert.Greater(d[0].AngularVelocity.y, 0);
            Assert.Greater(d[0].LinearVelocity.y, 0);
            Assert.AreEqual(0, d[1].LinearVelocity.x, .0001);
            Assert.True(engine.Select(second.id).Success);
            Assert.True(engine.Command.Neutral);
            engine.Submit(Input);
            engine.Advance(.005);
            Assert.Greater(d[1].LinearVelocity.x, 0);
            engine.Pause();
            var y = d[1].Position.y;
            engine.Advance(1);
            Assert.AreEqual(y, d[1].Position.y);
            engine.Step();
            Assert.AreEqual(6, physics.SimulationCount);
            Assert.True(engine.Command.Neutral);
        }

        [Test] public void LimitAndNewWorld()
        {
            config.criteria.duration = .05f;
            Run();
            engine.Advance(1);
            Assert.AreEqual(3, physics.SimulationCount);
            Assert.True(engine.Command.Neutral);
            engine.Restart();
            Assert.AreEqual(0, physics.SimulationCount);
            Assert.AreEqual(PhysicsProfile.Manual, engine.Session.Profile);
            engine.Advance(.02);
            Assert.AreEqual(0, engine.Session.Drones[0].LinearVelocity.x);
        }

        [Test] public void PreviewHasNoPhysics()
        {
            Run();
            var host = new VisualElement();
            var side = new VisualElement();
            using var panel = new SimulationPanel(host, side, engine, () => {});
            var view = side.Q<DiagnosticPreview>();
            var d = engine.Session.Drones[0];
            var corner = DiagnosticPreview.Corner(d, 0);
            Assert.AreEqual(d.Position.y, corner.y);
            Assert.AreEqual(0, physics.SimulationCount);
            engine.Advance(.1);
            engine.Pause();
            Assert.AreEqual(5, view.PublishedStep);
            Assert.AreNotEqual(corner, DiagnosticPreview.Corner(d, 0));
            engine.Stop();
            engine.Reset();
            Assert.AreEqual(0, view.PublishedStep);
            Assert.AreEqual(corner, DiagnosticPreview.Corner(engine.Session.Drones[0], 0));
            panel.Dispose();
            Assert.AreEqual(-1, view.PublishedStep);
            Assert.AreEqual(0, physics.SimulationCount);
        }

        [UnityTest] public IEnumerator ScreenButtonAndCapture()
        {
            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("ScenarioEditor");
            yield return null;
            var runner = Object.FindAnyObjectByType<SimulationRunner>();
            engine.Dispose();
            engine = runner.Engine;
            var host = runner.GetComponent<UIDocument>().rootVisualElement;
            Run();
            var controls = new ManualControlPanel(host, engine);
            controls.Refresh();
            var key = host.Q("hold-W");
            void Press()
            {
                using var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0 });
                down.target = key;
                key.SendEvent(down);
                Assert.AreEqual(1, engine.Command.Z);
            }
            Press();
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0 }))
            {
                up.target = key;
                key.SendEvent(up);
            }
            Assert.True(engine.Command.Neutral);
            Press();
            key.ReleasePointer(PointerId.mousePointerId);
            engine.PollInput();
            Assert.True(engine.Command.Neutral);
            Press();
            controls.Dispose();
            Assert.True(engine.Command.Neutral);
            Object.Destroy(runner.gameObject);
        }

        [Test] public void FocusLoss()
        {
            var obj = new GameObject("Manual test");
            try
            {
                var runner = obj.AddComponent<SimulationRunner>();
                runner.Initialize(validator);
                engine.Dispose();
                engine = runner.Engine;
                Run();
                obj.SendMessage("OnApplicationFocus", false);
                Assert.AreEqual(SimulationState.Paused, engine.State);
                Assert.True(engine.Command.Neutral);
                obj.SendMessage("OnApplicationFocus", true);
                engine.Resume();
                engine.Advance(.02);
                Assert.AreEqual(0, engine.Session.Drones[0].LinearVelocity.x);
                runner.enabled = false;
                Assert.False(engine.Session.PhysicsReady);
            }
            finally { Object.Destroy(obj); }
        }
    }
}
