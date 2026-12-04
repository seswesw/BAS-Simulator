using System;

namespace BAS.Domain
{
    public enum SensorStatus { Waiting, Available, Disabled, Unavailable, Error }

    // Value copies only. The model has no access to the runtime body or its mutable configuration.
    public readonly struct SensorFrame
    {
        public readonly Coordinates Position, Orientation, AngularVelocity;
        public SensorFrame(Coordinates position, Coordinates orientation, Coordinates angularVelocity)
        {
            Position = position;
            Orientation = orientation;
            AngularVelocity = angularVelocity;
        }
    }

    public readonly struct SensorReading
    {
        public readonly Guid RunId;
        public readonly string DroneId, SensorId, Name, Reason;
        public readonly SensorType Type;
        public readonly bool Enabled;
        public readonly float RequestedHz, Parameter;
        public readonly double EffectiveHz;
        public readonly SensorStatus Status;
        public readonly long Sequence;
        public readonly long? Step;
        public readonly double? Seconds;
        public readonly Coordinates? PositionMetres, OrientationDegrees, AngularRadiansPerSecond;
        public readonly float? DistanceMetres;

        public SensorReading(Guid run, string drone, SensorConfig config, double hz, SensorStatus status,
            string reason, long sequence = 0, long? step = null, double? seconds = null,
            Coordinates? position = null, Coordinates? angles = null, Coordinates? angular = null, float? distance = null)
        {
            RunId = run;
            DroneId = drone;
            SensorId = config.id;
            Name = config.name;
            Type = config.type;
            Enabled = config.enabled;
            RequestedHz = config.hz;
            Parameter = config.parameter;
            EffectiveHz = hz;
            Status = status;
            Reason = reason;
            Sequence = sequence;
            Step = step;
            Seconds = seconds;
            PositionMetres = position;
            OrientationDegrees = angles;
            AngularRadiansPerSecond = angular;
            DistanceMetres = distance;
        }
    }
}
