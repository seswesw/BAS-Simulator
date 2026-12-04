using System;
using System.Collections.Generic;
using BAS.Domain;

namespace BAS.Application
{
    // One registry per run. No clock, scene objects, event subscriptions or history buffer.
    public sealed class SensorSystem
    {
        sealed class Channel
        {
            public int Body;
            public SensorConfig Config;
            public Random Random;
            public bool Reported;
        }

        readonly Guid run;
        readonly Coordinates arena;
        readonly List<Channel> channels = new List<Channel>();
        readonly Dictionary<(string, string), int> index = new Dictionary<(string, string), int>();
        readonly SensorReading[] latest;
        readonly Action<string> warning;
        long lastStep;
        bool closed;
        public IReadOnlyList<SensorReading> Readings { get; }

        public SensorSystem(SimulationSession session, double interval, Action<string> warning = null, int seed = 12345)
        {
            if (!double.IsFinite(interval) || interval <= 0) throw new ArgumentOutOfRangeException(nameof(interval));
            this.warning = warning;
            run = session.RunId;
            arena = session.Arena;
            var config = session.Snapshot();
            var initial = new List<SensorReading>();
            for (int i = 0; i < config.drones.Count; i++)
            {
                var drone = config.drones[i];
                foreach (var sensor in drone.sensors)
                {
                    index.Add((drone.id, sensor.id), channels.Count);
                    channels.Add(new Channel { Body = i, Config = sensor,
                        Random = sensor.type == SensorType.GPS ? new Random(unchecked(seed + channels.Count)) : null });
                    bool camera = sensor.type == SensorType.Камера;
                    var status = !sensor.enabled ? SensorStatus.Disabled :
                        camera ? SensorStatus.Unavailable : SensorStatus.Waiting;
                    double rate = sensor.enabled && !camera ? Math.Min(sensor.hz, 1 / interval) : 0;
                    initial.Add(new SensorReading(run, drone.id, sensor, rate, status,
                        !sensor.enabled ? "Отключён в сценарии" : camera ?
                        "Получение изображения не реализовано в этой версии" : "Ожидание первого измерения"));
                }
            }
            latest = initial.ToArray();
            Readings = Array.AsReadOnly(latest);
        }

        public SensorReading Get(string drone, string sensor) => latest[index[(drone, sensor)]];
        public void Close() => closed = true;

        public void Publish(SimulationSession session)
        {
            if (closed || session.RunId != run || session.Steps <= lastStep ||
                (session.State != SimulationState.Running && session.State != SimulationState.Paused)) return;
            lastStep = session.Steps;
            for (int i = 0; i < channels.Count; i++)
            {
                var c = channels[i];
                var previous = latest[i];
                // Absolute deadlines avoid drift when the period isn't an integer number of steps.
                if (previous.EffectiveHz <= 0 || session.Seconds * previous.EffectiveHz + 1e-9 < previous.Sequence + 1) continue;
                var body = session.Drones[c.Body];
                var frame = new SensorFrame(body.Position, body.Orientation, body.AngularVelocity);
                try
                {
                    latest[i] = Measure(c, previous, frame, session.Steps, session.Seconds);
                }
                catch (Exception ex)
                {
                    latest[i] = new SensorReading(run, previous.DroneId, c.Config, previous.EffectiveHz,
                        SensorStatus.Error, ex.Message, previous.Sequence + 1, session.Steps, session.Seconds);
                    if (c.Reported) continue;
                    c.Reported = true;
                    try { warning?.Invoke(previous.Name + " · " + previous.SensorId + " — " + ex.Message); }
                    catch (Exception) { /* A failing log sink must not interrupt other channels. */ }
                }
            }
        }

        static Coordinates Checked(Coordinates v)
        {
            if (!float.IsFinite(v.x) || !float.IsFinite(v.y) || !float.IsFinite(v.z))
                throw new ArithmeticException("Некорректное значение датчика");
            return v;
        }

        SensorReading Measure(Channel c, SensorReading old, SensorFrame frame, long step, double seconds)
        {
            var p = frame.Position;
            var s = c.Config;
            Coordinates? position = null, angles = null, angular = null;
            float? distance = null;
            string reason = "";
            switch (s.type)
            {
                case SensorType.GPS:
                    if (s.parameter > 0)
                    {
                        // A point inside a sphere: Euclidean error is bounded by the A1 parameter.
                        double azimuth = 2 * Math.PI * c.Random.NextDouble();
                        double y = 2 * c.Random.NextDouble() - 1;
                        double radius = s.parameter * c.Random.NextDouble();
                        double horizontal = radius * Math.Sqrt(1 - y*y);
                        p.x += (float)(horizontal * Math.Cos(azimuth));
                        p.y += (float)(radius * y);
                        p.z += (float)(horizontal * Math.Sin(azimuth));
                    }
                    position = Checked(p);
                    break;
                case SensorType.IMU:
                    angles = Checked(frame.Orientation);
                    angular = Checked(frame.AngularVelocity);
                    break;
                case SensorType.Дальномер:
                    Checked(p);
                    if (Math.Abs(p.x) > arena.x/2 || Math.Abs(p.z) > arena.z/2 || p.y < 0)
                        reason = "Нет показания · вне площадки";
                    else if (p.y > s.parameter) reason = "Нет показания · превышена дальность";
                    else distance = p.y;
                    break;
                default: throw new InvalidOperationException("Неизвестная модель");
            }
            return new SensorReading(run, old.DroneId, s, old.EffectiveHz,
                reason.Length == 0 ? SensorStatus.Available : SensorStatus.Unavailable,
                reason, old.Sequence + 1, step, seconds, position, angles, angular, distance);
        }
    }
}
