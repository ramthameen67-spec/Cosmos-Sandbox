using System;

namespace Cosmos.Simulation
{
    /// <summary>
    /// Creates bodies with physically sensible defaults. Stellar values use piecewise main-sequence power laws
    /// (approximate, for ~0.1-50 solar masses); planetary radii use rough mass-radius relations per planet class.
    /// </summary>
    public static class BodyFactory
    {
        static int seedState = 1000;

        /// <summary>Deterministic pseudo-random seed source for procedural appearance.</summary>
        public static int NextSeed()
        {
            seedState = unchecked(seedState * 1103515245 + 12345);
            return (seedState >> 8) & 0x7FFFFF;
        }

        // ---------------------------------------------------------------- stars

        public static double MainSequenceLuminosity(double massSolar)   // in solar luminosities
        {
            if (massSolar < 0.43) return 0.23 * Math.Pow(massSolar, 2.3);
            if (massSolar < 2.0) return Math.Pow(massSolar, 4.0);
            if (massSolar < 55.0) return 1.4 * Math.Pow(massSolar, 3.5);
            return 32000.0 * massSolar;
        }

        public static double MainSequenceRadius(double massSolar)       // in solar radii
        {
            return massSolar < 1.0 ? Math.Pow(massSolar, 0.8) : Math.Pow(massSolar, 0.57);
        }

        public static double MainSequenceLifetimeYears(double massSolar)
        {
            double l = MainSequenceLuminosity(massSolar);
            return l > 0.0 ? 1e10 * massSolar / l : 1e10;
        }

        public static string SpectralLetter(double teff)
        {
            if (teff >= 30000.0) return "O";
            if (teff >= 10000.0) return "B";
            if (teff >= 7500.0) return "A";
            if (teff >= 6000.0) return "F";
            if (teff >= 5200.0) return "G";
            if (teff >= 3700.0) return "K";
            return "M";
        }

        public static void ApplyMainSequence(CelestialBody star)
        {
            double ms = star.Mass / PhysicalConstants.SolarMass;
            double l = MainSequenceLuminosity(ms);
            double r = MainSequenceRadius(ms);
            star.Luminosity = l * PhysicalConstants.SolarLuminosity;
            star.Radius = r * PhysicalConstants.SolarRadius;
            star.Temperature = PhysicalConstants.SolarTemperature * Math.Pow(l / (r * r), 0.25);
        }

        public static CelestialBody CreateStar(string name, double massSolar)
        {
            CelestialBody s = new CelestialBody();
            s.Name = name;
            s.Kind = BodyKind.Star;
            s.Stage = StarStage.MainSequence;
            s.Mass = massSolar * PhysicalConstants.SolarMass;
            ApplyMainSequence(s);
            s.RotationPeriod = (massSolar > 1.3 ? 1.0 : 25.0) * PhysicalConstants.SecondsPerDay;
            s.AgeYears = Math.Min(1e9, 0.1 * MainSequenceLifetimeYears(massSolar));
            s.Albedo = 0.0;
            s.AppearanceSeed = NextSeed();
            return s;
        }

        // ---------------------------------------------------------------- planets, moons, small bodies

        public static double DefaultRadiusFor(PlanetClass cls, double massKg)
        {
            double mE = massKg / PhysicalConstants.EarthMass;
            double rE;
            switch (cls)
            {
                case PlanetClass.GasGiant:
                    rE = 10.97 * Math.Pow(Math.Max(mE, 20.0) / 317.8, -0.04);
                    break;
                case PlanetClass.IceGiant:
                    rE = 3.88 * Math.Pow(Math.Max(mE, 1.0) / 17.15, 0.25);
                    break;
                case PlanetClass.Ocean:
                case PlanetClass.Frozen:
                    rE = 1.12 * Math.Pow(mE, 0.27);
                    break;
                default:
                    rE = Math.Pow(mE, 0.27);
                    break;
            }
            if (mE < 1e-3 && cls != PlanetClass.GasGiant && cls != PlanetClass.IceGiant)
                return Math.Pow(3.0 * massKg / (4.0 * Math.PI * 2800.0), 1.0 / 3.0);   // small bodies: rock-density sphere
            return rE * PhysicalConstants.EarthRadius;
        }

        /// <summary>Appearance defaults per class (visual only) plus a typical albedo.</summary>
        public static void ApplyClassLook(CelestialBody b)
        {
            switch (b.Class)
            {
                case PlanetClass.EarthLike: b.Albedo = 0.30; b.AtmosphereGlow = 0.9f; b.AtmosphereColor = new Rgb(0.32f, 0.55f, 1.0f); break;
                case PlanetClass.Ocean: b.Albedo = 0.30; b.AtmosphereGlow = 0.9f; b.AtmosphereColor = new Rgb(0.30f, 0.55f, 1.0f); break;
                case PlanetClass.SuperEarth: b.Albedo = 0.30; b.AtmosphereGlow = 0.8f; b.AtmosphereColor = new Rgb(0.40f, 0.62f, 1.0f); break;
                case PlanetClass.GasGiant: b.Albedo = 0.50; b.AtmosphereGlow = 0.45f; b.AtmosphereColor = new Rgb(0.95f, 0.80f, 0.60f); break;
                case PlanetClass.IceGiant: b.Albedo = 0.30; b.AtmosphereGlow = 0.7f; b.AtmosphereColor = new Rgb(0.45f, 0.75f, 1.0f); break;
                case PlanetClass.Desert: b.Albedo = 0.25; b.AtmosphereGlow = 0.3f; b.AtmosphereColor = new Rgb(1.0f, 0.70f, 0.45f); break;
                case PlanetClass.Frozen: b.Albedo = 0.60; b.AtmosphereGlow = 0.12f; b.AtmosphereColor = new Rgb(0.70f, 0.85f, 1.0f); break;
                case PlanetClass.Volcanic: b.Albedo = 0.10; b.AtmosphereGlow = 0.3f; b.AtmosphereColor = new Rgb(1.0f, 0.50f, 0.30f); break;
                case PlanetClass.Lava: b.Albedo = 0.08; b.AtmosphereGlow = 0.4f; b.AtmosphereColor = new Rgb(1.0f, 0.40f, 0.20f); break;
                default: b.Albedo = 0.12; b.AtmosphereGlow = 0.0f; b.AtmosphereColor = new Rgb(0.6f, 0.6f, 0.65f); break;
            }
        }

        public static CelestialBody CreatePlanet(string name, PlanetClass cls, double massEarth)
        {
            CelestialBody p = new CelestialBody();
            p.Name = name;
            p.Kind = BodyKind.Planet;
            p.Class = cls;
            p.Mass = massEarth * PhysicalConstants.EarthMass;
            p.Radius = DefaultRadiusFor(cls, p.Mass);
            bool giant = cls == PlanetClass.GasGiant || cls == PlanetClass.IceGiant;
            p.RotationPeriod = (giant ? 10.5 : 24.0) * 3600.0;
            p.AxialTiltDegrees = giant ? 12.0 : 23.4;
            p.AppearanceSeed = NextSeed();
            ApplyClassLook(p);
            return p;
        }

        public static CelestialBody CreateMoon(string name, PlanetClass cls, double massEarth)
        {
            CelestialBody m = CreatePlanet(name, cls, massEarth);
            m.Kind = BodyKind.Moon;
            m.RotationPeriod = 27.3 * PhysicalConstants.SecondsPerDay;
            m.AxialTiltDegrees = 1.5;
            return m;
        }

        public static CelestialBody CreateDwarfPlanet(string name, double massEarth)
        {
            CelestialBody d = CreatePlanet(name, PlanetClass.Frozen, massEarth);
            d.Kind = BodyKind.DwarfPlanet;
            d.AtmosphereGlow = 0.05f;
            d.RotationPeriod = 6.4 * PhysicalConstants.SecondsPerDay;
            return d;
        }

        public static CelestialBody CreateAsteroid(string name, double massKg)
        {
            CelestialBody a = new CelestialBody();
            a.Name = name;
            a.Kind = BodyKind.Asteroid;
            a.Class = PlanetClass.Rocky;
            a.Mass = massKg;
            a.Radius = Math.Pow(3.0 * massKg / (4.0 * Math.PI * 2400.0), 1.0 / 3.0);
            a.RotationPeriod = 6.0 * 3600.0;
            a.AxialTiltDegrees = 20.0;
            a.AppearanceSeed = NextSeed();
            a.AppearanceVariant = 2;
            ApplyClassLook(a);
            a.AtmosphereGlow = 0f;
            return a;
        }

        public static CelestialBody CreateComet(string name, double massKg, double radiusM)
        {
            CelestialBody c = CreateAsteroid(name, massKg);
            c.Kind = BodyKind.Comet;
            c.Class = PlanetClass.Frozen;
            c.Radius = radiusM;
            c.AtmosphereGlow = 0.12f;
            c.AtmosphereColor = new Rgb(0.62f, 0.78f, 1.0f);
            c.AppearanceVariant = 3;
            return c;
        }

        // ---------------------------------------------------------------- black holes

        /// <summary>Event-horizon (Schwarzschild) radius 2GM/c^2 of a non-rotating black hole.</summary>
        public static double SchwarzschildRadius(double massKg)
        {
            return 2.0 * PhysicalConstants.G * massKg / (PhysicalConstants.SpeedOfLight * PhysicalConstants.SpeedOfLight);
        }

        public static CelestialBody CreateBlackHole(string name, double massSolar)
        {
            CelestialBody h = new CelestialBody();
            h.Name = name;
            h.Kind = BodyKind.BlackHole;
            h.Stage = StarStage.BlackHole;
            h.Mass = massSolar * PhysicalConstants.SolarMass;
            h.Radius = SchwarzschildRadius(h.Mass);
            h.RotationPeriod = 0.0;
            h.Albedo = 0.0;
            h.AxialTiltDegrees = 12.0;
            h.AppearanceSeed = NextSeed();
            return h;
        }

        // ---------------------------------------------------------------- names

        public static string ClassName(PlanetClass c)
        {
            switch (c)
            {
                case PlanetClass.Rocky: return "Rocky planet";
                case PlanetClass.GasGiant: return "Gas giant";
                case PlanetClass.IceGiant: return "Ice giant";
                case PlanetClass.Ocean: return "Ocean world";
                case PlanetClass.Desert: return "Desert world";
                case PlanetClass.Frozen: return "Frozen world";
                case PlanetClass.Volcanic: return "Volcanic world";
                case PlanetClass.EarthLike: return "Earth-like planet";
                case PlanetClass.SuperEarth: return "Super-Earth";
                case PlanetClass.Lava: return "Lava world";
                default: return "Planet";
            }
        }

        public static string KindName(CelestialBody b)
        {
            switch (b.Kind)
            {
                case BodyKind.Star: return SpectralLetter(b.Temperature) + "-type star";
                case BodyKind.Moon: return "Moon (" + ClassName(b.Class).ToLowerInvariant() + ")";
                case BodyKind.DwarfPlanet: return "Dwarf planet";
                case BodyKind.Asteroid: return "Asteroid";
                case BodyKind.Comet: return "Comet";
                case BodyKind.BlackHole: return "Black hole";
                case BodyKind.NeutronStar: return "Neutron star";
                case BodyKind.Spacecraft: return "Spacecraft";
                default: return ClassName(b.Class);
            }
        }
    }
}
