using System.Collections;
using System.IO;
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

namespace BAS.Tests
{
    public class AlgorithmIntegrationTests
    {
        [UnityTest] public IEnumerator EditorToConsole()
        {
            yield return SceneManager.LoadSceneAsync("ScenarioEditor");
            yield return null;
            var runner = Object.FindAnyObjectByType<SimulationRunner>();
            var root = runner.GetComponent<UIDocument>().rootVisualElement;
            void Click(string text)
            {
                var button = root.Query<Button>().ToList().Single(b=>b.text==text);
                Assert.True(button.enabledInHierarchy,text);
                using var evt = NavigationSubmitEvent.GetPooled();
                evt.target = button;
                button.SendEvent(evt);
            }
            string id = root.Query<Label>().ToList().First(x=>x.text.StartsWith("ID  ")).text.Substring(4);
            string dir = Path.Combine(UnityEngine.Application.persistentDataPath,"Scenarios",id);
            Assert.False(Directory.Exists(dir));
            var e = runner.Engine;
            try
            {
                Click("Алгоритмы");
                Click("Редактор BAS Script");
                root.Q<TextField>("bas-source").value = "log(";
                Click("Проверить код");
                Assert.True(root.Query<Label>().ToList().Any(l=>l.text.Contains("Строка 1")));
                Click("Закрыть");
                Assert.NotNull(root.Q("bas-source"));
                Click("Загрузить пример");
                Assert.AreEqual("log(",root.Q<TextField>("bas-source").value);
                Click("Загрузить пример");
                Click("Проверить код");
                Click("Сохранить код");
                Click("Сохранить");
                Click("Подготовить сценарий");
                Click("Симуляция");
                Assert.AreEqual(ProgramState.NotLoaded,e.Algorithm.State);
                Click("Подготовить программу");
                Click("Запустить");
                Click("Пуск");
                Click("Пауза");
                Click("Один шаг");
                StringAssert.Contains("ожидание",e.Algorithm.Label);
                for(int i=0;i<5;i++) Click("Один шаг");
                StringAssert.Contains("доступны",e.Algorithm.Label);
                StringAssert.Contains("#2",root.Q<Label>("program-console").text);
                Click("Остановить");
                Click("Очистить консоль");
                Click("Один шаг");
                Assert.AreEqual(7,e.Session.Steps);
                Assert.Zero(e.Algorithm.Count);
                Click("Перезапуск");
                Assert.AreEqual(ProgramState.NotLoaded,e.Algorithm.State);
            }
            finally
            {
                runner.Shutdown();
                Object.Destroy(runner.gameObject);
                if (Directory.Exists(dir)) Directory.Delete(dir,true);
            }
            yield return null;
        }

        [UnityTest] public IEnumerator SamePhysicsAndCurrentMeasurement()
        {
            var scenario = DemoScenario.Create(ScenarioStorage.DemoFile);
            scenario.drones[0].sensors[0].hz = 50;
            scenario.drones[0].sensors[0].parameter = 0;
            var other = new DroneConfig { start = new Coordinates { x=3, y=4 } };
            other.algorithm.file = ScenarioStorage.DemoFile;
            scenario.drones.Add(other);
            UnityPhysicsEngine physics = null;
            using (var engine = new SimulationEngine(new ScenarioValidator((id,file)=>true),()=>physics=new UnityPhysicsEngine()))
            {
                Assert.True(engine.Prepare(scenario).Success);
                engine.SetProfile(PhysicsProfile.Manual);
                engine.SetSpeed(4);
                Assert.True(engine.PrepareProgram("log(sensor_value(\"GPS\", \"y\"))"));
                engine.StartProgram();
                engine.Start();
                engine.Advance(.005);
                Assert.AreEqual(1,physics.SimulationCount);
                Assert.AreEqual(1,engine.Readings[0].Step);
                Assert.AreEqual(engine.Session.Drones[0].Position.y,engine.Readings[0].PositionMetres.Value.y);
                StringAssert.Contains(((double)engine.Session.Drones[0].Position.y).ToString(System.Globalization.CultureInfo.InvariantCulture),engine.Algorithm.Output);
                engine.Select(other.id);
                Assert.Zero(engine.Algorithm.Count);
                Assert.False(engine.StartProgram());
                engine.PrepareProgram("log(sensor_available(\"GPS\"))");
                engine.StartProgram();
                engine.Advance(.005);
                Assert.AreEqual(ProgramState.Error,engine.Algorithm.State);
                Assert.AreEqual(SimulationState.Running,engine.State);
                Assert.AreEqual(2,physics.SimulationCount);
            }
            yield return null;
        }
    }
}
