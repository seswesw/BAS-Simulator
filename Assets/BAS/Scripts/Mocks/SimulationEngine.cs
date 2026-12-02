using BAS.Application;
using BAS.Domain;
namespace BAS.Mocks
{
    public sealed class SimulationEngine : ISimulationEngine { public void Prepare(Scenario scenario) { } }
    public sealed class FlightVisualizer { public void Show(Scenario scenario) { } }
    public sealed class MissionEvaluator { public void Evaluate(Scenario scenario) { } }
}
