using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using BAS.Application;
using BAS.Domain;
using BAS.Infrastructure;

namespace BAS.Tests
{
    public class ScenarioTests
    {
        class Spy : ISimulationEngine { public Scenario received; public void Prepare(Scenario s){received=s;} }
        string root;
        ScenarioStorage storage;
        ScenarioManager manager;
        Scenario s;
        Spy spy;
        [SetUp] public void Setup()
        {
            root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            storage=new ScenarioStorage(root,Path.Combine(UnityEngine.Application.streamingAssetsPath,"Demo"));
            s=DemoScenario.Create(ScenarioStorage.DemoFile);
            spy=new Spy(); manager=new ScenarioManager(storage,new ScenarioValidator(storage.Available),spy,s);
        }
        [TearDown] public void Cleanup(){Directory.Delete(root,true);}
        [Test] public void NewScenario(){manager.New(); Assert.AreNotSame(s,manager.Current); Assert.IsTrue(manager.Dirty);}
        [Test] public void UniqueIds(){Assert.AreNotEqual(new DroneConfig().id,new DroneConfig().id); Assert.AreNotEqual(s.id,new Scenario().id);}
        [Test] public void AddRemoveDrone(){var d=new DroneConfig(); s.drones.Add(d); Assert.AreEqual(2,s.drones.Count); s.drones.Remove(d); Assert.AreEqual(1,s.drones.Count);}
        [Test] public void AddRemovePoint(){var w=s.AddPoint(); Assert.AreEqual(5,w.order); s.RemovePoint(0); Assert.AreEqual(4,w.order);}
        [Test] public void Reorder(){var first=s.route[0]; s.MovePoint(0,3); Assert.AreSame(first,s.route[3]); CollectionAssert.AreEqual(new[]{1,2,3,4},s.route.Select(w=>w.order));}
        [Test] public void DemoPasses(){Assert.IsEmpty(manager.Check());}
        [Test] public void EmptyTitle(){s.name=" "; Assert.IsTrue(manager.Check().Any(i=>i.field=="Название"));}
        [Test] public void MissingFile(){s.drones[0].algorithm.file=""; Assert.IsTrue(manager.Check().Any(i=>i.field.EndsWith("Файл")));}
        [Test] public void NegativeMass(){s.drones[0].mass=-1; Assert.IsTrue(manager.Check().Any(i=>i.field.EndsWith("Масса")));}
        [Test] public void SpeedAndHeight(){s.route[0].speed=11;s.route[1].position.y=-1; Assert.AreEqual(2,manager.Check().Count);}
        [Test] public void IdentityOrderAndNumbers(){s.route[0].id=s.id;s.route[1].order=5;s.drones[0].sensors[0].hz=float.NaN;s.environment.temperature=float.PositiveInfinity; Assert.AreEqual(4,manager.Check().Count);}
        [Test] public void SaveAndReplace(){manager.Save(); s.name="Изменено";manager.Change();manager.Save();Assert.AreEqual(s.name,storage.Load(s.id).name);Assert.IsFalse(manager.Dirty);}
        [Test] public void RoundTrip()
        {
            var d=new DroneConfig(); s.drones.Add(d); d.start=new Coordinates{x=5,y=6,z=7};
            d.algorithm.file=storage.Import(s.id,Path.Combine(UnityEngine.Application.streamingAssetsPath,"Demo/example.py"));
            s.environment.windDirection=275;s.criteria.allPoints=false;s.description="Кириллица";
            manager.Save();manager.Open(s.id);
            Assert.AreEqual(UnityEngine.JsonUtility.ToJson(s),UnityEngine.JsonUtility.ToJson(manager.Current));Assert.IsEmpty(manager.Check());
        }
        [Test] public void FailedReplacementLeavesPreviousSave()
        {
            manager.Save(); var file=Path.Combine(root,s.id,"scenario.json");
            using(File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read))
            { s.name="Черновик"; Assert.Throws<IOException>(()=>manager.Save()); }
            Assert.AreEqual("Тестовая миссия",storage.Load(s.id).name);
        }
        [Test] public void CorruptJson(){manager.Save();File.WriteAllText(Path.Combine(root,s.id,"scenario.json"),"{");Assert.Throws<InvalidDataException>(()=>manager.Open(s.id));Assert.AreSame(s,manager.Current);}
        [Test] public void MissingSave(){Assert.Catch<IOException>(()=>manager.Open(s.id));}
        [Test] public void InvalidNotSent(){s.drones.Clear();Assert.IsNotEmpty(manager.Prepare());Assert.IsNull(spy.received);}
        [Test] public void ValidSent(){Assert.IsEmpty(manager.Prepare());Assert.AreSame(s,spy.received);}
        [Test] public void RejectUnsafeFilename(){Assert.IsFalse(storage.Available(s.id,"../example.py"));Assert.Throws<InvalidDataException>(()=>storage.Import(s.id,Path.Combine(root,"example.exe")));}
    }
}
