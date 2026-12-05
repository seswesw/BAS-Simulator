using System;
using System.IO;
using System.Linq;
using BAS.Application;
using BAS.Domain;
using BAS.Infrastructure;
using NUnit.Framework;

namespace BAS.Tests
{
    public class AlgorithmTests
    {
        Scenario scenario;
        SimulationEngine engine;
        AlgorithmRuntime P => engine.Algorithm;
        [SetUp] public void Setup()
        {
            scenario = DemoScenario.Create(ScenarioStorage.DemoFile);
            engine = new SimulationEngine(new ScenarioValidator((id,file)=>true),()=>new NullPhysicsEngine());
        }
        [TearDown] public void End() => engine.Dispose();

        void Run(string text)
        {
            Assert.True(engine.Prepare(scenario).Success);
            Assert.True(engine.PrepareProgram(text),P.Error);
            Assert.True(engine.StartProgram());
            Assert.True(engine.Start().Success);
        }

        [TestCase("import os")] [TestCase("exec(\"x\")")] [TestCase("while true:\n    log(1)")]
        [TestCase("log(System.IO)")] [TestCase("log(open(\"file\"))")] [TestCase("log(unknown)")]
        [TestCase("fly(1)")] [TestCase("log(time(1))")] [TestCase("a = [1]")]
        [TestCase("if true:\n  log(2)")] [TestCase("if true:")] [TestCase("log(\"bad)")]
        [TestCase("log(1); log(2)")] [TestCase("log(1e999)")] [TestCase("log(1) + 2")]
        public void Reject(string text) => Assert.Throws<BasError>(()=>BasParser.Check(text));

        [Test] public void LocationAndNoPartialExecution()
        {
            engine.Prepare(scenario);
            Assert.False(engine.PrepareProgram("log(2)\r\nx = @"));
            StringAssert.Contains("Строка 2, столбец 5",P.Error);
            Assert.False(engine.StartProgram());
            Assert.Zero(P.Count);
            Assert.DoesNotThrow(()=>BasParser.Check("log(1/0)"));
        }

        [Test] public void Bounds()
        {
            void Bad(string text) => Assert.Throws<BasError>(()=>BasParser.Check(text));
            Bad(string.Concat(Enumerable.Repeat("#я\n",10000)));
            Bad(new string(' ',1025));
            Bad("log(\""+new string('a',257)+"\")");
            Bad("x = "+new string('1',65));
            Bad("log("+new string('(',40)+"1"+new string(')',40)+")");
            Bad(string.Join("\n",Enumerable.Range(0,129).Select(i=>"x"+i+" = 1")));
            Bad(string.Concat(Enumerable.Repeat("log(1)\n",1000)));
            Bad(string.Concat(Enumerable.Range(0,18).Select(i=>new string(' ',4*i)+"if true:\n")));
        }

        [Test] public void StateAndTime()
        {
            Run("if step() == 1:\n    x = -2 + 3 * 4\nelse:\n    x = x + 1\nlog(x)\nlog(time())");
            Assert.Zero(P.Calls);
            engine.Advance(.02);
            StringAssert.Contains("   10",P.Output);
            engine.Pause();
            engine.Advance(1);
            for (int i=0;i<4;i++) engine.Step();
            Assert.AreEqual(1,P.Calls);
            engine.Step();
            Assert.AreEqual(2,P.Calls);
            Assert.AreEqual(.12,P.LastTime.Value,1e-8);
            StringAssert.Contains("   11",P.Output);
            engine.StopProgram();
            engine.Resume();
            engine.Advance(.1);
            Assert.AreEqual(2,P.Calls);
            engine.StartProgram();
            Assert.Zero(P.Count);
            engine.Advance(.02);
            Assert.AreEqual(ProgramState.Error,P.State);
            engine.Stop();
            Assert.False(engine.StartProgram());
            engine.Reset();
            Assert.IsNull(P.Source);
            Assert.Zero(P.Calls);
        }

        [TestCase("log(1/0)")] [TestCase("log(true + 2)")] [TestCase("if 1:\n    log(2)")]
        [TestCase("log(sensor_value(\"GPS\",\"y\"))")] [TestCase("log(sensor_available(\"other\"))")]
        [TestCase("set_label(3)")] [TestCase("log(false == 0)")]
        public void LocalFault(string source)
        {
            Run(source);
            engine.Advance(.2);
            Assert.AreEqual(ProgramState.Error,P.State);
            Assert.AreEqual(1,P.Calls);
            Assert.AreEqual(10,engine.Session.Steps);
            Assert.AreEqual(SimulationState.Running,engine.State);
            Assert.True(engine.PrepareProgram("log(1)"));
            Assert.True(engine.StartProgram());
            engine.Advance(.02);
            Assert.AreEqual(1,P.Count);
            Assert.IsEmpty(P.Error);
        }

        [TestCase("x = 1\n",251)] [TestCase("log(1)\n",11)]
        public void WorkLimits(string line,int n)
        {
            Run(string.Concat(Enumerable.Repeat(line,n)));
            engine.Advance(.02);
            Assert.AreEqual(ProgramState.Error,P.State);
            Assert.LessOrEqual(P.Count,10);
        }

        [Test] public void ConsoleAndBacklog()
        {
            Run("log(step())");
            engine.Advance(1);
            Assert.AreEqual(8,P.Calls);
            Assert.AreEqual(2,P.Skipped);
            for(int i=0;i<26;i++) engine.Advance(1);
            Assert.AreEqual(200,P.Count);
            P.ClearConsole();
            Assert.Zero(P.Count);
        }

        [Test] public void DuplicateAndDisabled()
        {
            var gps = scenario.drones[0].sensors[0];
            gps.enabled = false;
            scenario.drones[0].sensors.Add(new SensorConfig { name=gps.name });
            Run("log(sensor_available(\"GPS\"))");
            engine.Advance(.02);
            StringAssert.Contains("Неоднозначное",P.Error);
            engine.PrepareProgram("log(sensor_available(\"@"+gps.id+"\"))");
            engine.StartProgram();
            engine.Advance(.2);
            StringAssert.Contains("False",P.Output);
        }

        [Test] public void CopiesEncodingAndJson()
        {
            string root = Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            var store = new ScenarioStorage(root,Path.GetFullPath("Assets/StreamingAssets/Demo"));
            try
            {
                var id = scenario.id;
                string file = store.SaveScript(id,store.Example());
                scenario.drones[0].algorithm.file = file;
                store.Save(scenario);
                var saved = store.Load(id);
                Assert.AreEqual(file,saved.drones[0].algorithm.file);
                Assert.AreEqual(1,saved.formatVersion);
                Run(store.Source(id,file));
                File.WriteAllText(Path.Combine(root,id,file),"log(2)");
                engine.Advance(.02);
                StringAssert.Contains("ожидание",P.Label);
                File.WriteAllBytes(Path.Combine(root,id,file),new byte[]{255});
                Assert.Throws<System.Text.DecoderFallbackException>(()=>store.Source(id,file));
                File.WriteAllBytes(Path.Combine(root,id,file),new byte[32769]);
                Assert.Throws<InvalidDataException>(()=>store.Source(id,file));
                Assert.Throws<InvalidDataException>(()=>store.Source(id,"../counter.bas"));
                BasParser.Check(store.Example(true));
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root,true); }
        }
    }
}
