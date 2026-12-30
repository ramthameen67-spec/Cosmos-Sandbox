using System;

namespace Cosmos.Simulation
{
    [Serializable]
    public struct Rgb
    {
        public float r;
        public float g;
        public float b;
        public Rgb(float r, float g, float b) { this.r = r; this.g = g; this.b = b; }
    }

    /// <summary>
    /// Data model for one gravitating body. Everything is SI. Physical fields are what the integrator uses;
    /// "visual only" fields are documented as such and never influence the physics.
    /// </summary>
    [Serializable]
    public class CelestialBody
    {
        public int Id;
        public string Name = "Body";
        public BodyKind Kind = BodyKind.Planet;
        public PlanetClass Class = PlanetClass.Rocky;   // used when Kind is planet-like
        public StarStage Stage = StarStage.MainSequence; // used when Kind == Star

        // ---- Physical state (drives the simulation) ----
        public double Mass = PhysicalConstants.EarthMass;     // kg
        public double Radius = PhysicalConstants.EarthRadius; // m
        public Vec3d Position;                                // m, inertial simulation frame
        public Vec3d Velocity;                                // m/s

        // ---- Rotation (rendering + derived day length; spin dynamics are not simulated yet) ----
        public double RotationPeriod = 86400.0;  // s, negative = retrograde, 0 = not rotating
        public double AxialTiltDegrees = 0.0;
        public double SpinPhase = 0.0;           // radians at simulation time 0

        // ---- Thermal / optical ----
        public double Albedo = 0.3;              // Bond albedo 0..1
        public double Temperature = 288.0;       // K. Stars: effective temperature. Others: reference/surface value.
        public double Luminosity = 0.0;          // W (stars only)
        public double AgeYears = 0.0;

        // ---- Appearance (VISUAL ONLY, never affects physics) ----
        public int AppearanceSeed = 1;
        public int AppearanceVariant = 0;
        public float AtmosphereGlow = 0f;        // 0..1 atmosphere halo / haze strength
        public Rgb AtmosphereColor = new Rgb(0.4f, 0.6f, 1.0f);
        public float CloudCover = -1f;           // 0..1, negative = class default
        public float CloudOpacity = 1f;          // 0..1 multiplier on the generated clouds
        public float NightLights = 0f;           // 0..1 city-light intensity on the dark side (Earth preset only by default)
        public float RingInner = 0f;             // ring inner edge in body radii (0 = no rings)
        public float RingOuter = 0f;             // ring outer edge in body radii
        public float RingOpacity = 0.9f;         // 0..1
        public string TextureKey = "";           // optional Resources/PlanetTextures/<key>_albedo|_night|_clouds override

        // Editor hint: the body this one was spawned around. The orbit parent that is DISPLAYED is computed dynamically.
        public int ParentHintId = -1;

        // ---- Derived values ----
        public double Diameter { get { return 2.0 * Radius; } }
        public double Volume { get { return 4.0 / 3.0 * Math.PI * Radius * Radius * Radius; } }
        public double Density { get { double v = Volume; return v > 0.0 ? Mass / v : 0.0; } }
        public double GravitationalParameter { get { return PhysicalConstants.G * Mass; } }
        public double SurfaceGravity { get { return Radius > 0.0 ? PhysicalConstants.G * Mass / (Radius * Radius) : 0.0; } }
        public double EscapeVelocity { get { return Radius > 0.0 ? Math.Sqrt(2.0 * PhysicalConstants.G * Mass / Radius) : 0.0; } }
        public bool IsStar { get { return Kind == BodyKind.Star; } }

        public CelestialBody Clone() { return (CelestialBody)MemberwiseClone(); }
    }
}
