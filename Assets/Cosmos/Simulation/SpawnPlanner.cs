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
                () => Artwork(BodyFactory.CreatePlanet("New Earth-like Planet", PlanetClass.EarthLike, 1.0), "earth")));
            l.Add(new ObjectTemplate("rocky", "Rocky", "Airless, cratered world like Mercury.", P, 0.39,
                () => Artwork(BodyFactory.CreatePlanet("New Rocky Planet", PlanetClass.Rocky, 0.055), "mercury")));
            l.Add(new ObjectTemplate("desert", "Desert", "Dry rust-coloured world like Mars.", P, 1.52,
                () => Artwork(BodyFactory.CreatePlanet("New Desert Planet", PlanetClass.Desert, 0.107), "mars")));
            l.Add(new ObjectTemplate("gasgiant", "Gas giant", "Banded hydrogen-helium giant like Jupiter.", P, 5.2,
                () => Artwork(BodyFactory.CreatePlanet("New Gas Giant", PlanetClass.GasGiant, 317.8), "jupiter")));
            l.Add(new ObjectTemplate("icegiant", "Ice giant", "Cold blue giant like Neptune.", P, 30.0,
                () => Artwork(BodyFactory.CreatePlanet("New Ice Giant", PlanetClass.IceGiant, 17.1), "neptune")));
            l.Add(new ObjectTemplate("ocean", "Ocean world", "Global ocean with few islands.", P, 1.2,
                () => Artwork(BodyFactory.CreatePlanet("New Ocean World", PlanetClass.Ocean, 2.0), "earth")));
            l.Add(new ObjectTemplate("frozen", "Frozen", "Ice-covered world with cracked surface.", P, 3.0,
                () => Artwork(BodyFactory.CreatePlanet("New Frozen World", PlanetClass.Frozen, 0.6), "pluto")));
            l.Add(new ObjectTemplate("volcanic", "Volcanic", "Dark crust with glowing lava flows.", P, 0.7,
                () => Artwork(BodyFactory.CreatePlanet("New Volcanic World", PlanetClass.Volcanic, 0.9), "mars")));
            l.Add(new ObjectTemplate("lava", "Lava world", "Molten surface close to its star.", P, 0.1,
                () => Artwork(BodyFactory.CreatePlanet("New Lava World", PlanetClass.Lava, 1.6), "venus")));
            l.Add(new ObjectTemplate("superearth", "Super-Earth", "Rocky planet several times Earth's mass.", P, 1.8,
                () => Artwork(BodyFactory.CreatePlanet("New Super-Earth", PlanetClass.SuperEarth, 5.0), "earth")));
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
            l.Add(Moon("io", "Io", 8.9319e22, 1.8216e6, PlanetClass.Volcanic));
            l.Add(Moon("europa", "Europa", 4.7998e22, 1.5608e6, PlanetClass.Frozen));
            l.Add(Moon("ganymede", "Ganymede", 1.4819e23, 2.6312e6, PlanetClass.Frozen));
            l.Add(Moon("callisto", "Callisto", 1.0759e23, 2.4103e6, PlanetClass.Frozen));
            l.Add(Moon("titan", "Titan", 1.3452e23, 2.575e6, PlanetClass.Frozen));
            l.Add(Moon("enceladus", "Enceladus", 1.0802e20, 2.521e5, PlanetClass.Frozen));
            l.Add(Moon("tethys", "Tethys", 6.1745e20, 5.31e5, PlanetClass.Frozen));
            l.Add(Moon("dione", "Dione", 1.0955e21, 5.614e5, PlanetClass.Frozen));
            l.Add(Moon("rhea", "Rhea", 2.3065e21, 7.638e5, PlanetClass.Frozen));
            l.Add(Moon("iapetus", "Iapetus", 1.8056e21, 7.346e5, PlanetClass.Frozen));
            l.Add(Moon("mimas", "Mimas", 3.749e19, 1.982e5, PlanetClass.Frozen));
            l.Add(Moon("titania", "Titania", 3.527e21, 7.889e5, PlanetClass.Frozen));
            l.Add(Moon("oberon", "Oberon", 3.014e21, 7.614e5, PlanetClass.Frozen));
            l.Add(Moon("ariel", "Ariel", 1.353e21, 5.789e5, PlanetClass.Frozen));
            l.Add(Moon("umbriel", "Umbriel", 1.172e21, 5.848e5, PlanetClass.Frozen));
            l.Add(Moon("miranda", "Miranda", 6.59e19, 2.358e5, PlanetClass.Frozen));
            l.Add(Moon("triton", "Triton", 2.14e22, 1.3534e6, PlanetClass.Frozen));
            l.Add(Moon("nereid", "Nereid", 3.1e19, 1.7e5, PlanetClass.Frozen));
            l.Add(Moon("proteus", "Proteus", 4.4e19, 2.1e5, PlanetClass.Rocky));
            l.Add(Moon("phobos", "Phobos", 1.0659e16, 1.1266e4, PlanetClass.Rocky));
            l.Add(Moon("deimos", "Deimos", 1.4762e15, 6.2e3, PlanetClass.Rocky));
            l.Add(Moon("charon", "Charon", 1.586e21, 6.06e5, PlanetClass.Frozen));

            l.Add(new ObjectTemplate("asteroid", "Asteroid", "Small rocky body, about 10 km across.", A, 2.8,
                () => BodyFactory.CreateAsteroid("New Asteroid", 1e16)));
            l.Add(new ObjectTemplate("bigasteroid", "Large asteroid", "Vesta-class body, several hundred km across.", A, 2.4,
                () => BodyFactory.CreateAsteroid("Large Asteroid", 2.6e20)));
            l.Add(Asteroid("vesta", "Vesta", 2.59e20, 2.62e5, 2.36));
            l.Add(Asteroid("pallas", "Pallas", 2.04e20, 2.56e5, 2.77));
            l.Add(Asteroid("hygiea", "Hygiea", 8.32e19, 2.17e5, 3.14));
            l.Add(Asteroid("psyche", "16 Psyche", 2.29e19, 1.13e5, 2.92));
            l.Add(Asteroid("eros", "Eros", 6.69e15, 8.45e3, 1.46));
            l.Add(Asteroid("bennu", "Bennu", 7.3e10, 2.46e2, 1.13));
            l.Add(Asteroid("ryugu", "Ryugu", 4.5e11, 4.35e2, 1.19));
            l.Add(Asteroid("itokawa", "Itokawa", 3.51e10, 1.65e2, 1.32));
            l.Add(Asteroid("apophis", "Apophis", 6.1e10, 1.7e2, 0.92));
            l.Add(Comet("halley", "1P/Halley", 2.2e14, 5.5e3, 17.8));
            l.Add(Comet("67p", "67P/Churyumov-Gerasimenko", 1.0e13, 2.0e3, 3.46));
            l.Add(Comet("hale-bopp", "Hale-Bopp", 1.3e16, 3.0e4, 5.4));
            l.Add(Comet("encke", "2P/Encke", 7.0e13, 2.4e3, 2.2));
            l.Add(Comet("borrelly", "19P/Borrelly", 2.0e13, 2.0e3, 3.6));
            l.Add(new ObjectTemplate("dwarf", "Dwarf planet", "Pluto-like icy dwarf planet.", A, 39.5,
                () => { CelestialBody b = BodyFactory.CreateDwarfPlanet("New Dwarf Planet", 0.0022); b.TextureKey = "pluto"; return b; }));
            l.Add(Dwarf("ceres", "Ceres", "Largest object in the asteroid belt.", 9.3835e20, 4.73e5, 2.77, "ceres"));
            l.Add(Dwarf("pluto", "Pluto", "Icy dwarf planet with a large moon, Charon.", 1.303e22, 1.1883e6, 39.48, "pluto"));
            l.Add(Dwarf("eris", "Eris", "Massive scattered-disc dwarf planet.", 1.6466e22, 1.163e6, 67.78, "eris"));
            l.Add(Dwarf("haumea", "Haumea", "Rapidly rotating elongated dwarf planet.", 4.006e21, 8.16e5, 43.13, "haumea"));
            l.Add(Dwarf("makemake", "Makemake", "Bright Kuiper-belt dwarf planet.", 3.1e21, 7.15e5, 45.7, "makemake"));
            l.Add(Dwarf("gonggong", "Gonggong", "Distant icy dwarf planet with a moon.", 1.75e21, 6.15e5, 67.5, "gonggong"));
            l.Add(Dwarf("quaoar", "Quaoar", "Kuiper-belt dwarf planet with a ring system.", 1.4e21, 5.55e5, 43.7, "quaoar"));
            l.Add(Dwarf("sedna", "Sedna", "Extremely distant detached object.", 1.0e21, 5.0e5, 506.0, "sedna"));
            l.Add(Dwarf("orcus", "Orcus", "Resonant Kuiper-belt dwarf planet.", 6.3e20, 4.55e5, 39.2, "orcus"));
            l.Add(new ObjectTemplate("blackhole", "Black hole", "Stellar-mass black hole (10 solar masses).", O, 0.0,
                () => BodyFactory.CreateBlackHole("Black Hole", 10.0)));
            l.Add(new ObjectTemplate("imbh", "Intermediate BH", "Intermediate-mass black hole (1,000 solar masses).", O, 0.0,
                () => BodyFactory.CreateBlackHole("Intermediate Black Hole", 1000.0)));
            l.Add(new ObjectTemplate("smbh", "Supermassive BH", "Galactic-centre black hole like Sagittarius A*.", O, 0.0,
                () => BodyFactory.CreateBlackHole("Supermassive Black Hole", 4.0e6)));
            return l.ToArray();
        }

        static ObjectTemplate Moon(string id, string name, double massKg, double radiusM, PlanetClass cls)
        {
            return new ObjectTemplate(id, name, "Named natural satellite. Place it in orbit around a planet.", TemplateCategory.Moons, 0.0, () =>
            {
                CelestialBody b = BodyFactory.CreateMoon(name, cls, massKg / PhysicalConstants.EarthMass);
                b.Mass = massKg;
                b.Radius = radiusM;
                return b;
            });
        }

        static ObjectTemplate Asteroid(string id, string name, double massKg, double radiusM, double orbitAU)
        {
            return new ObjectTemplate(id, name, "Named small Solar System body.", TemplateCategory.Asteroids, orbitAU, () =>
            {
                CelestialBody b = BodyFactory.CreateAsteroid(name, massKg);
                b.Radius = radiusM;
                return b;
            });
        }

        static ObjectTemplate Comet(string id, string name, double massKg, double radiusM, double orbitAU)
        {
            return new ObjectTemplate(id, name, "Icy comet nucleus. Place it into an eccentric orbit.", TemplateCategory.Other, orbitAU, () =>
                BodyFactory.CreateComet(name, massKg, radiusM));
        }

        static CelestialBody Artwork(CelestialBody body, string textureKey)
        {
            body.TextureKey = textureKey;
            return body;
        }

        static ObjectTemplate Dwarf(string id, string name, string blurb, double massKg, double radiusM, double orbitAU, string texture)
        {
            return new ObjectTemplate(id, name, blurb, TemplateCategory.Asteroids, orbitAU, () =>
            {
                CelestialBody b = BodyFactory.CreateDwarfPlanet(name, massKg / PhysicalConstants.EarthMass);
                b.Radius = radiusM;
                b.TextureKey = texture;
                b.RotationPeriod = 8.0 * PhysicalConstants.SecondsPerHour;
                return b;
            });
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
