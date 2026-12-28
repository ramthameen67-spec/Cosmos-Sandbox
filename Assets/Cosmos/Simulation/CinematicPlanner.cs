using System;
using System.Collections.Generic;

namespace Cosmos.Simulation
{
    /// <summary>One camera shot for cinematic mode. Angles are in radians in the camera's frame (yaw = atan2(y, x)).</summary>
    public struct CinematicShot
    {
        public int BodyId;
        public double Distance;             // from the subject's centre, metres
        public float Yaw, YawRate;          // start angle and drift per second
        public float Pitch, PitchDrift;
        public float Dolly;                 // distance multiplier reached at the end (push in or pull out)
        public float AimYawDegrees;         // places the subject slightly off-centre
        public float Seconds;
    }

    /// <summary>Plans trailer-style shots: what to film, from where, lit how, and how the camera moves.</summary>
    public static class CinematicPlanner
    {
        public const float ShotSeconds = 9f;
        public const float FadeSeconds = 0.8f;
        public const int MaxSubjects = 8;

        /// <summary>The preferred body first (usually the selection), then the most cinematic bodies.</summary>
        public static List<int> Subjects(SimulationWorld w, int preferredId)
        {
            List<CelestialBody> order = new List<CelestialBody>(w.Bodies);
            order.Sort((a, b) =>
            {
                int c = Score(b).CompareTo(Score(a));
                return c != 0 ? c : b.Mass != a.Mass ? b.Mass.CompareTo(a.Mass) : a.Id.CompareTo(b.Id);
            });
            List<int> ids = new List<int>();
            if (w.Get(preferredId) != null) ids.Add(preferredId);
            for (int i = 0; i < order.Count && ids.Count < MaxSubjects; i++)
                if (order[i].Id != preferredId) ids.Add(order[i].Id);
            return ids;
        }

        static int Score(CelestialBody b)
        {
            if (b.Kind == BodyKind.BlackHole) return 100;
            if (b.IsStar) return 80;
            if (b.RingOuter > 0f) return 70;
            if (b.Kind == BodyKind.Planet)
                return b.Class == PlanetClass.EarthLike ? 65 : b.Class == PlanetClass.GasGiant ? 55 : b.Class == PlanetClass.Lava ? 50 : 40;
            return b.Kind == BodyKind.Moon ? 30 : 10;
        }

        public static CinematicShot Shot(SimulationWorld w, int bodyId, int index)
        {
            CelestialBody b = w.Get(bodyId);
            if (b == null) return new CinematicShot { BodyId = -1, Seconds = ShotSeconds };
            bool blackHole = b.Kind == BodyKind.BlackHole, ringed = b.RingOuter > 0f;
            double radii = blackHole ? 24.0 : b.IsStar ? 5.4 : ringed ? 6.4 : b.Kind == BodyKind.Planet ? 3.7 : 4.6;

            // Film from an angle relative to the light so there is a shadow side and a terminator.
            CelestialBody sun = null;
            for (int i = 0; i < w.Bodies.Count; i++)
            {
                CelestialBody o = w.Bodies[i];
                if (o.Id != b.Id && o.IsStar && (sun == null || o.Luminosity > sun.Luminosity)) sun = o;
            }
            double light = sun != null ? Math.Atan2(sun.Position.y - b.Position.y, sun.Position.x - b.Position.x) : 1.7 * index;
            float[] side = { 0.95f, -1.9f, 1.45f, -0.75f, 2.2f };
            float[] height = { 0.16f, 0.05f, 0.3f, -0.1f };
            int k = Math.Abs(index);

            return new CinematicShot
            {
                BodyId = bodyId,
                Distance = b.Radius * radii,
                Yaw = (float)(light + side[k % side.Length]),
                YawRate = k % 2 == 0 ? 0.045f : -0.04f,
                Pitch = blackHole ? 0.11f : ringed ? 0.34f : height[k % height.Length],
                PitchDrift = k % 2 == 0 ? 0.06f : -0.05f,
                Dolly = k % 2 == 0 ? 0.82f : 1.18f,
                AimYawDegrees = k % 3 == 0 ? 0f : (k % 3 == 1 ? 9f : -9f),
                Seconds = ShotSeconds
            };
        }

        /// <summary>Black overlay opacity: fades in from black at the start and out to black at the end.</summary>
        public static float FadeAlpha(float t, float seconds)
        {
            float a = 0f;
            if (t < FadeSeconds) a = 1f - t / FadeSeconds;
            if (t > seconds - FadeSeconds) a = Math.Max(a, (t - (seconds - FadeSeconds)) / FadeSeconds);
            return a < 0f ? 0f : a > 1f ? 1f : a;
        }
    }
}
