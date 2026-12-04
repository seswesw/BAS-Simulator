using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;

namespace BAS.Domain
{
    public enum SimulationState { Idle, Ready, Running, Paused, Stopped, Faulted }
    public enum StopReason { None, User, TimeLimitReached, Restart, Fault, Disposed }
    public enum EventLevel { Info, Warning, Error }
    public enum DroneStatus { Initialized, Active, Paused, Stopped, Faulted }
    public enum PhysicsProfile { FreeFall, Symmetric, Asymmetric, Manual }

    public sealed class DroneRuntimeState
    {
        public string Id { get; }
        public string Name { get; }
        public string Model { get; }
        public Coordinates InitialPosition { get; }
        public Coordinates Position { get; internal set; }
        public Coordinates Orientation { get; internal set; }
        public Coordinates LinearVelocity { get; internal set; }
        public Coordinates AngularVelocity { get; internal set; }
        public DroneStatus Status { get; internal set; }
        public int Contacts { get; internal set; }
        public bool OnGround { get; internal set; }

        internal DroneRuntimeState(DroneConfig drone)
        {
            Id = drone.id;
            Name = drone.name;
            Model = drone.model;
            InitialPosition = Position = drone.start;
        }
    }

    public sealed class SimulationSession
    {
        // Store the v1 configuration by value, including nested lists and algorithm bindings.
        readonly byte[] configuration;
        public Guid RunId { get; } = Guid.NewGuid();
        public string ScenarioId { get; }
        public string Name { get; }
        public DateTime CreatedUtc { get; } = DateTime.UtcNow;
        public DateTime? StartedUtc { get; internal set; }
        public DateTime? StoppedUtc { get; internal set; }
        public SimulationState State { get; internal set; }
        public StopReason Reason { get; internal set; }
        public string Error { get; internal set; }
        public long Steps { get; internal set; }
        public double Seconds { get; internal set; }
        public double Speed { get; internal set; }
        public double Duration { get; }
        public Coordinates Arena { get; }
        public PhysicsProfile Profile { get; internal set; }
        public bool PhysicsReady { get; internal set; }
        public IReadOnlyList<DroneRuntimeState> Drones { get; }

        public Scenario Snapshot()
        {
            using var stream = new MemoryStream(configuration, false);
            return (Scenario)new DataContractJsonSerializer(typeof(Scenario)).ReadObject(stream);
        }

        internal SimulationSession(Scenario scenario, double speed)
        {
            using var stream = new MemoryStream();
            new DataContractJsonSerializer(typeof(Scenario)).WriteObject(stream, scenario);
            configuration = stream.ToArray();
            ScenarioId = scenario.id;
            Name = scenario.name;
            Arena = scenario.environment.size;
            Speed = speed;
            Duration = double.Parse(scenario.criteria.duration.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                System.Globalization.CultureInfo.InvariantCulture);
            Drones = scenario.drones.Select(d => new DroneRuntimeState(d)).ToList().AsReadOnly();
        }
    }

    public sealed class SimulationEvent
    {
        public DateTime Utc { get; } = DateTime.UtcNow;
        public double Seconds { get; }
        public Guid RunId { get; }
        public string Kind { get; }
        public EventLevel Level { get; }
        public string Message { get; }

        public SimulationEvent(SimulationSession session, string kind, EventLevel level, string message)
        {
            Seconds = session?.Seconds ?? 0;
            RunId = session?.RunId ?? Guid.Empty;
            Kind = kind;
            Level = level;
            Message = message;
        }
    }
}
