namespace Cosmos.Simulation
{
    // Explicit values keep future save files stable if members are reordered.
    public enum BodyKind { Star = 0, Planet = 1, Moon = 2, DwarfPlanet = 3, Asteroid = 4, Comet = 5, BlackHole = 6, NeutronStar = 7, Spacecraft = 8 }

    public enum PlanetClass { Rocky = 0, GasGiant = 1, IceGiant = 2, Ocean = 3, Desert = 4, Frozen = 5, Volcanic = 6, EarthLike = 7, SuperEarth = 8, Lava = 9 }

    public enum StarStage { Protostar = 0, MainSequence = 1, RedGiant = 2, WhiteDwarf = 3, NeutronStar = 4, BlackHole = 5 }

    /// <summary>Maps to the timestep accuracy factor (eta) used by the adaptive leapfrog integrator.</summary>
    public enum PhysicsQuality { Fast = 0, Balanced = 1, Accurate = 2, Precise = 3 }
}
