using BAS.Application;
using BAS.Domain;
using BAS.Infrastructure;
using UnityEngine;

namespace BAS.Presentation
{
    [DisallowMultipleComponent]
    public sealed class SimulationRunner : MonoBehaviour
    {
        public SimulationEngine Engine { get; private set; }

        public void Initialize(ScenarioValidator validator)
        {
            Shutdown();
            Engine = new SimulationEngine(validator, () => new NullPhysicsEngine());
        }

        void Update()
        {
            if (Engine?.State == SimulationState.Running)
                Engine.Advance(Time.unscaledDeltaTime);
        }

        public void Shutdown()
        {
            Engine?.Dispose();
            Engine = null;
        }

        void OnDestroy() => Shutdown();
    }
}
