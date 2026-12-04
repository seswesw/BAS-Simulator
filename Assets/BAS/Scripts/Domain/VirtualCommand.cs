using System;

namespace BAS.Domain
{
    public readonly struct VirtualCommand
    {
        public readonly Guid Run;
        public readonly string Id;
        public readonly float X, Y, Z, Turn;
        public bool Neutral => X == 0 && Y == 0 && Z == 0 && Turn == 0;

        public VirtualCommand(Guid run, string id, float x, float y, float z, float turn)
        {
            Run = run;
            Id = id;
            double length = Math.Max(1, Math.Sqrt((double)x*x + (double)z*z));
            X = (float)(x / length);
            Z = (float)(z / length);
            Y = float.IsFinite(y) ? Math.Clamp(y, -1, 1) : y;
            Turn = float.IsFinite(turn) ? Math.Clamp(turn, -1, 1) : turn;
        }

        public bool Valid => float.IsFinite(X) && float.IsFinite(Y) && float.IsFinite(Z) && float.IsFinite(Turn);
    }
}
