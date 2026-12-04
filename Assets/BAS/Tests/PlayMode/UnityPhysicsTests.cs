using System.Collections;
using System.Linq;
using BAS.Application;
using BAS.Domain;
using BAS.Infrastructure;
using BAS.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using static BAS.Domain.SimulationState;
using Object = UnityEngine.Object;

namespace BAS.Tests
{
    public class UnityPhysicsTests
    {
        Scenario config;
        SimulationEngine engine;
        UnityPhysicsEngine physics;
        readonly ScenarioValidator validator = new ScenarioValidator((id, file) => file == ScenarioStorage.DemoFile);
        DroneRuntimeState Drone => engine.Session.Drones[0];
        static Scene[] Worlds() => Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt)
            .Where(s => s.isLoaded && s.name.StartsWith(UnityPhysicsEngine.ScenePrefix)).ToArray();
        static Rigidbody[] Bodies() => Worlds().SelectMany(s => s.GetRootGameObjects())
            .Where(o => o.activeSelf).Select(o => o.GetComponent<Rigidbody>()).Where(b => b != null).ToArray();

        [SetUp] public void SetUp()
        {
            config = DemoScenario.Create(ScenarioStorage.DemoFile);
            engine = new SimulationEngine(validator, () => physics = new UnityPhysicsEngine(), UnityPhysicsEngine.Validate);
        }

        [UnityTearDown] public IEnumerator CleanUp()
        {
            engine.Dispose();
            for (int i = 0; i < 30 && Worlds().Length > 0; i++) yield return null;
            Assert.IsEmpty(Worlds(), "Мир остался загружен");
        }

        void Prepare()
        {
            var result = engine.Prepare(config);
            Assert.IsTrue(result.Success, result.Message);
            Assert.AreEqual(Ready, engine.State);
            Assert.IsTrue(engine.Session.PhysicsReady);
        }

        [UnityTest] public IEnumerator IsolatedReadyAndPause()
        {
            var gravity = Physics.gravity;
            var mode = Physics.simulationMode;
            float scale = Time.timeScale, fixedTime = Time.fixedDeltaTime;
            config.drones[0].mass = 2;
            Prepare();
            var body = Bodies().Single();
            Assert.AreEqual(2, body.mass);
            Assert.IsFalse(body.isKinematic);
            Assert.IsTrue(body.useGravity);
            Assert.AreNotEqual(Physics.defaultPhysicsScene, body.gameObject.scene.GetPhysicsScene());
            Assert.AreEqual(5, body.position.y);
            Assert.AreEqual(Vector3.zero, body.linearVelocity);
            yield return null;
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(5, body.position.y);
            Assert.AreEqual(0, physics.SimulationCount);
            var outside = new GameObject("Контрольное тело");
            try
            {
                var external = outside.AddComponent<Rigidbody>();
                Assert.AreEqual(Physics.defaultPhysicsScene, outside.scene.GetPhysicsScene());
                engine.Start();
                engine.Pause();
                engine.Step();
                Assert.AreEqual(1, physics.SimulationCount);
                Assert.AreEqual(.02, engine.Session.Seconds);
                Assert.AreEqual(Paused, engine.State);
                Assert.Less(Drone.Position.y, 5);
                Assert.AreEqual(-.196f, Drone.LinearVelocity.y, .002f);
                Assert.AreEqual(Vector3.zero, external.linearVelocity);
                var pos = body.position;
                var velocity = body.linearVelocity;
                var rotation = body.rotation;
                yield return new WaitForFixedUpdate();
                yield return null;
                Assert.AreEqual(pos, body.position);
                Assert.AreEqual(rotation, body.rotation);
                Assert.AreEqual(velocity, body.linearVelocity);
                Assert.AreEqual(1, engine.Session.Steps);
                Assert.AreEqual(gravity, Physics.gravity);
                Assert.AreEqual(mode, Physics.simulationMode);
                Assert.AreEqual(scale, Time.timeScale);
                Assert.AreEqual(fixedTime, Time.fixedDeltaTime);
            }
            finally { Object.Destroy(outside); }
        }

        [Test] public void LegacyGroundStartAndContactTimestamp()
        {
            var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
            const string id = "0ed92defdd8842178619cb0998ddc1a5";
            var folder = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, id));
            try
            {
                System.IO.File.Copy("Assets/BAS/Tests/EditMode/ScenarioV1.json",
                    System.IO.Path.Combine(folder.FullName, "scenario.json"));
                var storage = new ScenarioStorage(root, System.IO.Path.GetFullPath("Assets/StreamingAssets/Demo"));
                config = storage.Load(id);
                Prepare();
                Assert.AreEqual(0, Bodies().Single().position.y);
                engine.Start();
                engine.Pause();
                engine.Step();
                Assert.IsTrue(Drone.OnGround);
                Assert.AreEqual(.02, engine.Log.Events.Single(e => e.Kind == "Contact").Seconds);
                Assert.AreEqual(0, config.drones[0].start.y);
            }
            finally { System.IO.Directory.Delete(root, true); }
        }

        [Test] public void FloorContactAndStop()
        {
            Prepare(); engine.Start();
            for (int i = 0; i < 5; i++) engine.Advance(1);
            Assert.AreEqual(0, Drone.Position.y, .025f);
            Assert.IsTrue(Drone.OnGround);
            Assert.AreEqual(1, Drone.Contacts);
            int count = engine.Log.Events.Count(e => e.Kind == "Contact");
            Assert.GreaterOrEqual(count, 1);
            engine.Advance(1);
            Assert.AreEqual(count, engine.Log.Events.Count(e => e.Kind == "Contact"));
            engine.Stop();
            var end = Drone.Position;
            Assert.IsFalse(engine.Advance(1).Success);
            Assert.AreEqual(end, Drone.Position);
            Assert.AreEqual(300, physics.SimulationCount);
            engine.Reset();
            Assert.AreEqual(0, Drone.Contacts);
            Assert.IsFalse(Drone.OnGround);
            Assert.AreEqual(5, Drone.Position.y);
            Assert.AreEqual(0, Bodies().Single().linearVelocity.sqrMagnitude);
        }

        [Test] public void ProfilesAndObservation()
        {
            Prepare();
            Assert.IsTrue(engine.SetProfile(PhysicsProfile.Symmetric).Success);
            Assert.AreEqual(0, physics.SimulationCount);
            engine.Start();
            Assert.IsFalse(engine.SetProfile(PhysicsProfile.FreeFall).Success);
            engine.Advance(.2);
            Assert.AreEqual(5, Drone.Position.y, .005f);
            Assert.AreEqual(0, Drone.AngularVelocity.z, .001f);
            engine.Pause();
            Assert.IsTrue(engine.SetProfile(PhysicsProfile.Asymmetric).Success);
            Assert.AreEqual(10, physics.SimulationCount);
            var body = Bodies().Single();
            long before = 0, after = 0;
            float observed = 0;
            engine.BeforeStep += s => before = s.Steps;
            engine.AfterStep += s => { after = s.Steps; observed = s.Drones[0].AngularVelocity.z; };
            engine.Step();
            Assert.AreEqual(10, before);
            Assert.AreEqual(11, after);
            Assert.AreEqual(11, physics.SimulationCount);
            Assert.Greater(Mathf.Abs(observed), .01f);
            Assert.AreEqual(body.angularVelocity.z, observed, .0001f);
            Assert.AreEqual(body.rotation.eulerAngles.z, Drone.Orientation.z, .0001f);
            Assert.AreEqual(.22, engine.Session.Seconds, 1e-8);
        }

        [Test] public void TwoBodiesOneContactPair()
        {
            var second = new DroneConfig { start = new Coordinates { y = 0 } };
            second.algorithm.file = ScenarioStorage.DemoFile;
            config.drones.Add(second);
            Prepare();
            Assert.AreEqual(2, Bodies().Length);
            Assert.AreEqual(1, Bodies().Select(b => b.gameObject.scene.handle).Distinct().Count());
            Assert.AreEqual(second.id, engine.Session.Drones[1].Id);
            Assert.AreEqual(0, engine.Session.Drones[1].Position.y);
            engine.Start(); engine.Advance(.2);
            Assert.Greater(Drone.Position.y, 4);
            Assert.AreEqual(0, engine.Session.Drones[1].Position.y, .02f);
            engine.Advance(1);
            var pairs = engine.Log.Events.Where(e=>e.Kind=="Contact" && e.Message.Contains(Drone.Id) && e.Message.Contains(second.id)).ToList();
            Assert.IsNotEmpty(pairs);
            Assert.AreEqual(pairs.Count, pairs.Select(e=>e.Seconds).Distinct().Count());
            Assert.Greater(pairs[0].Seconds, .8);
        }

        [TestCase(.25, 2)] [TestCase(.5, 4)] [TestCase(1, 8)] [TestCase(2, 16)] [TestCase(4, 32)]
        public void FramePartitionAndSpeed(double speed, int steps)
        {
            Prepare(); engine.SetSpeed(speed); engine.Start();
            engine.Advance(.16);
            Assert.AreEqual(steps, physics.SimulationCount);
            Assert.AreEqual(steps * .02, engine.Session.Seconds, 1e-9);
            var position = Drone.Position;
            var velocity = Drone.LinearVelocity;
            engine.Restart();
            for (int i=0; i<16; i++) engine.Advance(.01);
            Assert.AreEqual(steps, physics.SimulationCount);
            Assert.AreEqual(position.y, Drone.Position.y, .0001f);
            Assert.AreEqual(velocity.y, Drone.LinearVelocity.y, .0001f);
        }

        [Test] public void TimeLimitAndBacklog()
        {
            config.criteria.duration = .05f;
            Prepare(); engine.Start(); engine.Advance(2);
            Assert.AreEqual(StopReason.TimeLimitReached, engine.Session.Reason);
            Assert.AreEqual(3, physics.SimulationCount);
            Assert.AreEqual(.06, engine.Session.Seconds, 1e-9);
            engine.Advance(.1);
            Assert.AreEqual(3, physics.SimulationCount);
            config.criteria.duration = 10;
            Prepare(); engine.Start(); engine.Advance(2);
            Assert.AreEqual(64, physics.SimulationCount);
            engine.Advance(0);
            Assert.AreEqual(100, physics.SimulationCount);
        }

        [UnityTest] public IEnumerator ReplacementAndDispose()
        {
            Prepare(); engine.Start(); engine.Advance(.2);
            Assert.IsFalse(engine.Prepare(config).Success);
            var id = engine.Session.RunId;
            engine.Restart();
            Assert.AreNotEqual(id, engine.Session.RunId);
            Assert.AreEqual(1, Bodies().Length);
            Assert.AreEqual(5, Drone.Position.y);
            Assert.AreEqual(0, Drone.LinearVelocity.y);
            engine.Stop(); Prepare();
            for (int i=0; i<5; i++) Assert.IsTrue(engine.Reset().Success);
            Assert.AreEqual(1, Bodies().Length);
            engine.Dispose(); engine.Dispose();
            yield return null;
            Assert.AreEqual(0, Bodies().Length);
        }

        [Test] public void InvalidPlacementAndPartialInitialization()
        {
            Prepare();
            var old = engine.Session;
            config.drones[0].start.x = 50;
            Assert.IsFalse(engine.Prepare(config).Success);
            Assert.AreSame(old, engine.Session);
            Assert.IsTrue(old.PhysicsReady);
            using var partial = new UnityPhysicsEngine();
            var bad = old.Snapshot();
            bad.drones.Add(new DroneConfig { start = new Coordinates { x = 3 } });
            Assert.Throws<System.ArgumentException>(()=>partial.Initialize(bad,new[]{Drone,Drone}));
            Assert.AreEqual(1, Bodies().Length);
            Assert.Throws<System.ArgumentOutOfRangeException>(()=>physics.Step(double.NaN));
            Assert.AreEqual(0, physics.SimulationCount);
        }

        [UnityTest] public IEnumerator LostBodyFaultsAndRecovers()
        {
            Prepare(); engine.Start();
            Object.Destroy(Bodies().Single().gameObject);
            yield return null;
            Assert.IsFalse(engine.Advance(.1).Success);
            Assert.AreEqual(Faulted, engine.State);
            Assert.AreEqual(0, engine.Session.Steps);
            Assert.IsTrue(engine.Log.Events.Any(e=>e.Level == EventLevel.Error));
            Assert.IsTrue(engine.Reset().Success);
            Assert.AreEqual(1, Bodies().Length);
        }

        [UnityTest] public IEnumerator RuntimePanelUsesSolver()
        {
            yield return SceneManager.LoadSceneAsync("ScenarioEditor");
            yield return null;
            var runner = Object.FindAnyObjectByType<SimulationRunner>();
            var root = runner.GetComponent<UIDocument>().rootVisualElement;
            void Click(string name)
            {
                var button = root.Query<Button>().ToList().Single(b => b.text == name);
                using var evt = NavigationSubmitEvent.GetPooled();
                evt.target = button;
                button.SendEvent(evt);
            }
            Click("Подготовить сценарий"); Click("Симуляция");
            Assert.AreEqual(1, Bodies().Length);
            StringAssert.Contains("Unity Physics · готов", root.Q<Label>("physics-module").text);
            var selector = root.Q<DropdownField>("profile");
            selector.index = 2;
            Click("Пуск");
            Assert.IsFalse(selector.enabledInHierarchy);
            Click("Пауза"); Click("Один шаг");
            Assert.AreEqual(PhysicsProfile.Asymmetric, runner.Engine.Session.Profile);
            Assert.AreNotEqual(0, runner.Engine.Session.Drones[0].AngularVelocity.z);
            StringAssert.Contains("Угловая скорость", root.Q<Label>("body-values").text);
            Assert.IsTrue(root.Q("position").visible);
            var owned = runner.Engine;
            runner.enabled = false;
            Assert.AreEqual(StopReason.Disposed, owned.Session.Reason);
            Assert.IsEmpty(Bodies());
            Assert.IsFalse(owned.Reset().Success);
            runner.enabled = true;
            Click("Сброс");
            Assert.AreEqual(Ready, owned.State);
            Assert.AreEqual(1, Bodies().Length);
            Click("Пуск");
            Object.Destroy(runner.gameObject);
            yield return null;
            Assert.AreEqual(StopReason.Disposed, owned.Session.Reason);
        }
    }
}
