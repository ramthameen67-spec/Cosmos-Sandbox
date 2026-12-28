using System.Collections.Generic;

namespace Cosmos.Simulation
{
    /// <summary>A deep copy of the world's physical state. Used by undo/redo and the save system.</summary>
    public sealed class WorldSnapshot
    {
        public string Name = "Untitled Simulation";
        public double SimTime;
        public int NextId = 1;
        public readonly List<CelestialBody> Bodies = new List<CelestialBody>();

        public static WorldSnapshot Capture(SimulationWorld w)
        {
            WorldSnapshot s = new WorldSnapshot { Name = w.Name, SimTime = w.SimTime, NextId = w.NextId };
            // CelestialBody holds only values and strings, so a member-wise clone is a full copy.
            for (int i = 0; i < w.Bodies.Count; i++) s.Bodies.Add(w.Bodies[i].Clone());
            return s;
        }

        public void ApplyTo(SimulationWorld w)
        {
            w.Name = Name;
            w.Restore(Bodies, SimTime, NextId);
        }
    }
}
