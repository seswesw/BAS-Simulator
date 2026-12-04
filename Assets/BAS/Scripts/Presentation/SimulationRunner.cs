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
            Engine = new SimulationEngine(validator, () => new UnityPhysicsEngine(),
                scenario => isActiveAndEnabled ? UnityPhysicsEngine.Validate(scenario) : "Компонент симуляции выключен.");
        }

        void OnApplicationPause(bool paused) { if (paused) OnApplicationFocus(false); }

        void OnApplicationFocus(bool focused)
        {
            if (focused || Engine == null) return;
            Engine.ClearInput();
            if (Engine.State == SimulationState.Running) Engine.Pause();
        }

        void Update()
        {
            if (Engine?.State == SimulationState.Running)
            {
                Engine.PollInput();
                Engine.Advance(Time.unscaledDeltaTime);
            }
        }

        public void Shutdown()
        {
            Engine?.Dispose();
            Engine = null;
        }

        // Keep A1's command target valid when only the runner is toggled.
        void OnDisable() => Engine?.Deactivate();
        void OnDestroy() => Shutdown();
    }
}
