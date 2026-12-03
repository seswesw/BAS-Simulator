using System;
using System.Collections.Generic;
using BAS.Domain;

namespace BAS.Application
{
    public interface IScenarioRepository { void Save(Scenario scenario); Scenario Load(string id); }
    public interface ISimulationEngine { void Prepare(Scenario scenario); }
    public sealed class ScenarioManager
    {
        readonly IScenarioRepository repository;
        readonly ISimulationEngine engine;
        readonly ScenarioValidator validator;
        public Scenario Current { get; private set; }
        public bool Dirty { get; private set; }
        public ScenarioManager(IScenarioRepository repository, ScenarioValidator validator, ISimulationEngine engine, Scenario initial)
        { this.repository=repository; this.validator=validator; this.engine=engine; Current=initial; }
        public void New() { Current=new Scenario(); Change(); }
        public void Open(string id) { Current=repository.Load(id); Dirty=false; }
        public void Change() { Current.modified=DateTime.UtcNow.ToString("O"); Dirty=true; }
        public void Save() { repository.Save(Current); Dirty=false; }
        public List<ValidationIssue> Check() => validator.Check(Current);
        public List<ValidationIssue> Prepare()
        {
            var issues=Check();
            if (issues.Exists(i=>i.severity==Severity.Error)) return issues;
            if (engine is ISimulationControl control)
            {
                var result = control.TryPrepare(Current);
                if (!result.Success) issues.Add(new ValidationIssue("Симуляция", result.Message));
            }
            else engine.Prepare(Current);
            return issues;
        }
    }
}
