using System;
using System.Collections.Generic;
using BAS.Domain;

namespace BAS.Application
{
    public sealed class SimulationClock
    {
        public double Interval { get; }
        public long Steps { get; private set; }
        public double Seconds => Steps * Interval;
        public double Pending { get; private set; }
        public bool Due => Pending >= Interval * (1 - 1e-10);

        public SimulationClock(double interval = 0.02)
        {
            if (!(interval > 0) || double.IsInfinity(interval))
                throw new ArgumentOutOfRangeException(nameof(interval));
            Interval = interval;
        }

        public bool Accumulate(double delta)
        {
            if (!(delta >= 0) || double.IsInfinity(Pending + delta)) return false;
            Pending += delta;
            return true;
        }

        internal void Commit(bool manual)
        {
            if (!manual) Pending = Math.Max(0, Pending - Interval);
            Steps = checked(Steps + 1);
        }

        public void Reset()
        {
            Pending = 0;
            Steps = 0;
        }
    }

    public sealed class SimulationEventLog
    {
        readonly Queue<SimulationEvent> entries = new Queue<SimulationEvent>();
        public const int Capacity = 1000;
        public long Revision { get; private set; }
        public IReadOnlyList<SimulationEvent> Events => entries.ToArray();

        internal void Add(SimulationEvent item)
        {
            if (entries.Count == Capacity) entries.Dequeue();
            entries.Enqueue(item);
            Revision++;
        }
    }
}
