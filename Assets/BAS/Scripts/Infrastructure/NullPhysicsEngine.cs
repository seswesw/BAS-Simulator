using System.Collections.Generic;
using BAS.Application;
using BAS.Domain;

namespace BAS.Infrastructure
{
    public sealed class NullPhysicsEngine : IPhysicsEngine
    {
        public void Initialize(Scenario configuration, IReadOnlyList<DroneRuntimeState> drones) { }
        public void Step(double seconds) { }
        public void Reset() { }
        public void Dispose() { }
    }
}
