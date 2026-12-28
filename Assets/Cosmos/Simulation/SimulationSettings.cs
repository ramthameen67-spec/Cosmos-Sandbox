using System;

namespace Cosmos.Simulation
{
    [Serializable]
    public class SimulationSettings
    {
        /// <summary>Eta: each substep is at most eta * (shortest pairwise dynamical timescale). Smaller = more accurate, slower.</summary>
        public double TimestepAccuracy = 0.02;

        /// <summary>Hard cap on substeps per Advance() call (safety net).</summary>
        public int MaxStepsPerAdvance = 200000;

        /// <summary>Wall-clock budget per Advance() call in ms (0 = unlimited, used by deterministic tests).</summary>
        public double MaxAdvanceMilliseconds = 8.0;

        public int MaxBodies = 200;
        public bool EnableCollisions = true;

        /// <summary>Floor on a substep (s) so a pathological close pair cannot stall the loop.</summary>
        public double MinSubstepSeconds = 1e-4;

        public static double AccuracyFor(PhysicsQuality q)
        {
            switch (q)
            {
                case PhysicsQuality.Fast: return 0.05;
                case PhysicsQuality.Balanced: return 0.02;
                case PhysicsQuality.Accurate: return 0.01;
                default: return 0.004;
            }
        }

        public void Apply(PhysicsQuality q) { TimestepAccuracy = AccuracyFor(q); }
    }
}
