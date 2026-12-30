using System;

namespace Cosmos.Simulation
{
    /// <summary>
    /// Double-precision 3D vector used for all physical state. The simulation assembly has no
    /// dependency on UnityEngine, so it can be unit-tested outside the editor and later moved to Jobs/Burst.
    /// Frame convention: right-handed, X/Y span the reference (ecliptic) plane, +Z is "north".
    /// </summary>
    [Serializable]
    public struct Vec3d
    {
        public double x;
        public double y;
        public double z;

        public Vec3d(double x, double y, double z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public static readonly Vec3d Zero = new Vec3d(0.0, 0.0, 0.0);

        public double SqrMagnitude { get { return x * x + y * y + z * z; } }
        public double Magnitude { get { return Math.Sqrt(x * x + y * y + z * z); } }

        public Vec3d Normalized
        {
            get
            {
                double m = Math.Sqrt(x * x + y * y + z * z);
                if (m <= 0.0) return Zero;
                return new Vec3d(x / m, y / m, z / m);
            }
        }

        public bool IsFinite
        {
            get
            {
                return !(double.IsNaN(x) || double.IsInfinity(x) ||
                         double.IsNaN(y) || double.IsInfinity(y) ||
                         double.IsNaN(z) || double.IsInfinity(z));
            }
        }

        public static double Dot(Vec3d a, Vec3d b) { return a.x * b.x + a.y * b.y + a.z * b.z; }

        public static Vec3d Cross(Vec3d a, Vec3d b)
        {
            return new Vec3d(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        }

        public static double Distance(Vec3d a, Vec3d b) { return (a - b).Magnitude; }

        public static Vec3d operator +(Vec3d a, Vec3d b) { return new Vec3d(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vec3d operator -(Vec3d a, Vec3d b) { return new Vec3d(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static Vec3d operator -(Vec3d a) { return new Vec3d(-a.x, -a.y, -a.z); }
        public static Vec3d operator *(Vec3d a, double s) { return new Vec3d(a.x * s, a.y * s, a.z * s); }
        public static Vec3d operator *(double s, Vec3d a) { return new Vec3d(a.x * s, a.y * s, a.z * s); }
        public static Vec3d operator /(Vec3d a, double s) { return new Vec3d(a.x / s, a.y / s, a.z / s); }

        public override string ToString()
        {
            return "(" + x.ToString("G6") + ", " + y.ToString("G6") + ", " + z.ToString("G6") + ")";
        }
    }
}
