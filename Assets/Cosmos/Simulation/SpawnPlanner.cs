using System;
using System.Collections.Generic;

namespace Cosmos.Simulation
{
    public enum TemplateCategory { Planets = 0, Stars = 1, Moons = 2, Asteroids = 3, Other = 4 }

    /// <summary>One entry in the object library (the grid in the Add panel).</summary>
    public sealed class ObjectTemplate
    {
        public string Id;
        public string Name;
        public string Blurb;
        public TemplateCategory Category;
        public double OrbitDistanceAU;      // default distance from a Sun-like parent
        public bool AllowClassChoice;       // "Custom planet" lets the player pick any planet class
        public Func<CelestialBody> Create;

        public ObjectTemplate(string id, string name, string blurb, TemplateCategory category, double orbitAU, Func<CelestialBody> create)
        {
            Id = id; Name = name; Blurb = blurb; Category = category; OrbitDistanceAU = orbitAU; Create = create;
        }
    }

    public static class ObjectTemplates
    {
        public static readonly ObjectTemplate[] All = Build();

        static ObjectTemplate[] Build()
        {
            List<ObjectTemplate> l = new List<ObjectTemplate>();
            TemplateCategory P = TemplateCategory.Planets, S = TemplateCategory.Stars, M = TemplateCategory.Moons, A = TemplateCategory.Asteroids, O = TemplateCategory.Other;

            l.Add(new ObjectTemplate("earthlike", "Earth-like", "Temperate world with oceans, continents and clouds.", P, 1.0,
                () => { CelestialBody b = BodyFactory.CreatePlanet("New Earth-like Planet", PlanetClass.EarthLike, 1.0); return b; }));
            l.Add(new ObjectTemplate("rocky", "Rocky", "Airless, cratered world like Mercury.", P, 0.39,
                () => BodyFactory.CreatePlanet("New Rocky Planet", PlanetClass.Rocky, 0.055)));
            l.Add(new ObjectTemplate("desert", "Desert", "Dry rust-coloured world like Mars.", P, 1.52,
                () => BodyFactory.CreatePlanet("New Desert Planet", PlanetClass.Desert, 0.107)));
            l.Add(new ObjectTemplate("gasgiant", "Gas giant", "Banded hydrogen-helium giant like Jupiter.", P, 5.2,
                () => BodyFactory.CreatePlanet("New Gas Giant", PlanetClass.GasGiant, 317.8)));
            l.Add(new ObjectTemplate("icegiant", "Ice giant", "Cold blue giant like Neptune.", P, 30.0,
                () => BodyFactory.CreatePlanet("New Ice Giant", PlanetClass.IceGiant, 17.1)));
            l.Add(new ObjectTemplate("ocean", "Ocean world", "Global ocean with few islands.", P, 1.2,
                () => BodyFactory.CreatePlanet("New Ocean World", PlanetClass.Ocean, 2.0)));
            l.Add(new ObjectTemplate("frozen", "Frozen", "Ice-covered world with cracked surface.", P, 3.0,
                () => BodyFactory.CreatePlanet("New Frozen World", PlanetClass.Frozen, 0.6)));
            l.Add(new ObjectTemplate("volcanic", "Volcanic", "Dark crust with glowing lava flows.", P, 0.7,
                () => BodyFactory.CreatePlanet("New Volcanic World", PlanetClass.Volcanic, 0.9)));
            l.Add(new ObjectTemplate("lava", "Lava world", "Molten surface close to its star.", P, 0.1,
                () => BodyFactory.CreatePlanet("New Lava World", PlanetClass.Lava, 1.6)));
            l.Add(new ObjectTemplate("superearth", "Super-Earth", "Rocky planet several times Earth's mass.", P, 1.8,
                () => BodyFactory.CreatePlanet("New Super-Earth", PlanetClass.SuperEarth, 5.0)));
            ObjectTemplate custom = new ObjectTemplate("custom", "Custom planet", "Pick any planet class and tune every property.", P, 1.0,
                () => BodyFactory.CreatePlanet("Custom Planet", PlanetClass.Rocky, 1.0));
            custom.AllowClassChoice = true;
            l.Add(custom);

            l.Add(new ObjectTemplate("reddwarf", "Red dwarf", "Small, cool, long-lived star (0.2 solar masses).", S, 0.0,
                () => BodyFactory.CreateStar("Red Dwarf", 0.2)));
            l.Add(new ObjectTemplate("orangedwarf", "Orange dwarf", "K-type star (0.7 solar masses).", S, 0.0,
                () => BodyFactory.CreateStar("Orange Dwarf", 0.7)));
            l.Add(new ObjectTemplate("sunlike", "Sun-like", "G-type star like our Sun.", S, 0.0,
                () => BodyFactory.CreateStar("Sun-like Star", 1.0)));
            l.Add(new ObjectTemplate("whitestar", "White star", "A-type star (1.8 solar masses).", S, 0.0,
                () => BodyFactory.CreateStar("White Star", 1.8)));
            l.Add(new ObjectTemplate("bluestar", "Blue star", "Hot, bright B-type star (5 solar masses).", S, 0.0,
                () => BodyFactory.CreateStar("Blue Star", 5.0)));

            l.Add(new ObjectTemplate("moon", "Rocky moon", "Grey cratered moon like ours.", M, 0.0,
                () => { CelestialBody b = BodyFactory.CreateMoon("New Moon", PlanetClass.Rocky, 0.0123); b.AppearanceVariant = 1; return b; }));
            l.Add(new ObjectTemplate("icymoon", "Icy moon", "Bright ice shell like Europa.", M, 0.0,
                () => BodyFactory.CreateMoon("New Icy Moon", PlanetClass.Frozen, 0.008)));
            l.Add(new ObjectTemplate("volcmoon", "Volcanic moon", "Sulphur and lava like Io.", M, 0.0,
                () => { CelestialBody b = BodyFactory.CreateMoon("New Volcanic Moon", PlanetClass.Volcanic, 0.015); b.AppearanceVariant = 1; return b; }));

            l.Add(new ObjectTemplate("asteroid", "Asteroid", "Small rocky body, about 10 km across.", A, 2.8,
                () => BodyFactory.CreateAsteroid("New Asteroid", 1e16)));
            l.Add(new ObjectTemplate("bigasteroid", "Large asteroid", "Vesta-class body, several hundred km across.", A, 2.4,
                () => BodyFactory.CreateAsteroid("Large Asteroid", 2.6e20)));
            l.Add(new ObjectTemplate("dwarf", "Dwarf planet", "Pluto-like icy dwarf planet.", A, 39.5,
                () => BodyFactory.CreateDwarfPlanet("New Dwarf Planet", 0.0022)));
            l.Add(new ObjectTemplate("blackhole", "Black hole", "Stellar-mass black hole (10 solar masses).", O, 0.0,
                () => BodyFactory.CreateBlackHole("Black Hole", 10.0)));
            l.Add(new ObjectTemplate("imbh", "Intermediate BH", "Intermediate-mass black hole (1,000 solar masses).", O, 0.0,
                () => BodyFactory.CreateBlackHole("Intermediate Black Hole", 1000.0)));
            l.Add(new ObjectTemplate("smbh", "Supermassive BH", "Galactic-centre black hole like Sagittarius A*.", O, 0.0,
                () => BodyFactory.CreateBlackHole("Supermassive Black Hole", 4.0e6)));
            return l.ToArray();
        }

        public static ObjectTemplate Find(string id)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].Id == id) return All[i];
            return null;
        }
    }

    /// <summary>Orbit description used when inserting a new body around a parent. Angles in degrees.</summary>
    public sealed class SpawnOrbit
    {
        public double Distance;          // periapsis distance from the parent's centre (m)
        public double Eccentricity;
        public double InclinationDeg;    // 0..180 (above 90 = retrograde)
        public double RaanDeg;
        public double ArgPeriDeg;
        public double TrueAnomalyDeg;
    }

    public static class SpawnPlanner
    {
        /// <summary>Selected body if any, otherwise the most massive body, otherwise null (empty world).</summary>
        public static CelestialBody DefaultParent(SimulationWorld w, CelestialBody selected)
        {
            if (selected != null && w.Get(selected.Id) != null) return selected;
            CelestialBody best = null;
            for (int i = 0; i < w.Bodies.Count; i++)
                if (best == null || w.Bodies[i].Mass > best.Mass) best = w.Bodies[i];
            return best;
        }

        public static double MinimumDistance(CelestialBody child, CelestialBody parent)
        {
            return 1.5 * (parent.Radius + child.Radius);
        }

        /// <summary>Hill-sphere radius of the parent inside ITS parent (Infinity for the root of the hierarchy).</summary>
        public static double HillLimit(SimulationWorld w, CelestialBody parent)
        {
            int[] par = OrbitalMechanics.ResolveParents(w.Bodies);
            int idx = w.Bodies.IndexOf(parent);
            if (idx < 0 || par[idx] < 0) return double.PositiveInfinity;
            CelestialBody gp = w.Bodies[par[idx]];
            return OrbitalMechanics.HillRadius(Vec3d.Distance(parent.Position, gp.Position), parent.Mass, gp.Mass);
        }

        public static double DefaultDistance(ObjectTemplate t, CelestialBody child, CelestialBody parent, SimulationWorld w)
        {
            if (parent == null) return 0.0;
            double d;
            if (child.Kind == BodyKind.BlackHole) return Math.Max(5.0 * PhysicalConstants.AU, MinimumDistance(child, parent));
            if (parent.Kind == BodyKind.BlackHole)
            {
                double au2 = (t != null && t.OrbitDistanceAU > 0.0) ? t.OrbitDistanceAU : 1.0;
                return Math.Max(au2 * PhysicalConstants.AU, 200.0 * parent.Radius);
            }
            if (parent.Kind == BodyKind.Star)
            {
                double lum = Math.Sqrt(Math.Max(parent.Luminosity / PhysicalConstants.SolarLuminosity, 1e-4));
                double au = (t != null && t.OrbitDistanceAU > 0.0) ? t.OrbitDistanceAU : 1.0;
                d = au * PhysicalConstants.AU * lum;
                if (child.Kind == BodyKind.Star) d = 0.5 * PhysicalConstants.AU;
            }
            else
            {
                d = 30.0 * parent.Radius;
                double limit = HillLimit(w, parent);
                if (!double.IsInfinity(limit) && d > 0.3 * limit) d = 0.3 * limit;
            }
            return Math.Max(d, MinimumDistance(child, parent));
        }

        /// <summary>Sets child.Position/Velocity so it moves on the described Kepler orbit around the (moving) parent.</summary>
        public static void PlaceInOrbit(CelestialBody child, CelestialBody parent, SpawnOrbit o)
        {
            double e = Math.Max(0.0, Math.Min(0.98, o.Eccentricity));
            double a = o.Distance / (1.0 - e);
            double mu = PhysicalConstants.G * (parent.Mass + child.Mass);
            double d2r = PhysicalConstants.DegToRad;
            Vec3d r, v;
            OrbitalMechanics.ToState(a, e, o.InclinationDeg * d2r, o.RaanDeg * d2r, o.ArgPeriDeg * d2r, o.TrueAnomalyDeg * d2r, mu, out r, out v);
            child.Position = parent.Position + r;
            child.Velocity = parent.Velocity + v;
            child.ParentHintId = parent.Id;
        }

        /// <summary>Orbit through a clicked point on the parent's reference plane: the point becomes the periapsis.</summary>
        public static SpawnOrbit OrbitThroughPoint(CelestialBody parent, Vec3d point, double eccentricity, double inclinationDeg)
        {
            Vec3d rel = point - parent.Position;
            SpawnOrbit o = new SpawnOrbit();
            o.Distance = Math.Sqrt(rel.x * rel.x + rel.y * rel.y);
            o.Eccentricity = eccentricity;
            o.InclinationDeg = inclinationDeg;
            o.RaanDeg = Math.Atan2(rel.y, rel.x) * PhysicalConstants.RadToDeg;
            o.ArgPeriDeg = 0.0;
            o.TrueAnomalyDeg = 0.0;
            return o;
        }

        public static void Randomize(SpawnOrbit o, Random rng)
        {
            o.RaanDeg = rng.NextDouble() * 360.0;
            o.ArgPeriDeg = rng.NextDouble() * 360.0;
            o.TrueAnomalyDeg = rng.NextDouble() * 360.0;
        }
    }
}
