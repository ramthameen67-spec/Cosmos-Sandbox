using System;
using Cosmos.Simulation;
using UnityEngine;

namespace Cosmos.Runtime
{
    /// <summary>
    /// Maps simulation space (metres, doubles, right-handed, Z north) into Unity view space (floats, Y up) centred on the
    /// camera focus: a floating origin with a zoom-dependent unit scale, so precision holds from metres to light-years.
    /// </summary>
    public struct ViewFrame
    {
        public const double MaxUnits = 1e5;

        public Vec3d Origin;
        public double MetersPerUnit;
        public Vector3 CameraPosition;
        public Vector3 CameraForward;
        public float TanHalfFov;
        public float ScreenHeight;

        public static Vector3 Axis(Vec3d v) { return new Vector3((float)v.x, (float)v.z, (float)v.y); }

        /// <summary>View position of a sphere. Very distant spheres are pulled in along the line of sight, keeping their apparent size.</summary>
        public Vector3 Place(Vec3d simPosition, double simRadius, out float viewRadius)
        {
            double inv = 1.0 / MetersPerUnit;
            double x = (simPosition.x - Origin.x) * inv, y = (simPosition.y - Origin.y) * inv, z = (simPosition.z - Origin.z) * inv;
            double r = simRadius * inv;
            double d = Math.Sqrt(x * x + y * y + z * z);
            if (d > MaxUnits)
            {
                double k = MaxUnits / d;
                x *= k; y *= k; z *= k; r *= k;
            }
            viewRadius = (float)r;
            return new Vector3((float)x, (float)z, (float)y);
        }

        public Vector3 Point(Vec3d simPosition) { float unused; return Place(simPosition, 0.0, out unused); }
        public Vec3d ToSim(Vector3 v) { return Origin + new Vec3d(v.x, v.z, v.y) * MetersPerUnit; }
        public float PixelSize(float depth) { return 2f * Mathf.Max(depth, 1e-5f) * TanHalfFov / Mathf.Max(ScreenHeight, 1f); }
        public float Depth(Vector3 p) { return Vector3.Dot(p - CameraPosition, CameraForward); }
    }
}
