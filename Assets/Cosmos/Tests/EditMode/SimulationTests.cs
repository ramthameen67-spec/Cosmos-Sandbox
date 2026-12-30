using System;
using Cosmos.Procedural;
using Cosmos.Simulation;
using NUnit.Framework;

namespace Cosmos.Tests
{
    public class SimulationTests
    {
        static SimulationWorld TwoBody(out CelestialBody sun, out CelestialBody earth)
        {
            SimulationWorld w = new SimulationWorld();
            w.Settings.MaxAdvanceMilliseconds = 0.0;   // deterministic: never cut a step short
            sun = w.Add(BodyFactory.CreateStar("Sun", 1.0));
            earth = BodyFactory.CreatePlanet("Earth", PlanetClass.EarthLike, 1.0);
            SpawnPlanner.PlaceInOrbit(earth, sun, new SpawnOrbit { Distance = PhysicalConstants.AU });
            w.Add(earth);
            w.RecenterToBarycenter();
            return w;
        }

        static OrbitalElements Elements(CelestialBody b, CelestialBody p)
        {
            return OrbitalMechanics.FromState(b.Position - p.Position, b.Velocity - p.Velocity, PhysicalConstants.G * (p.Mass + b.Mass));
        }

        [Test]
        public void CircularOrbitConservesEnergyAndShape()
        {
            CelestialBody s, e;
            SimulationWorld w = TwoBody(out s, out e);
            double e0 = w.TotalEnergy();
            for (int i = 0; i < 36; i++) w.Advance(PhysicalConstants.SecondsPerYear / 12.0);
            Assert.Less(Math.Abs(w.TotalEnergy() / e0 - 1.0), 1e-4);
            Assert.Less(Elements(e, s).Eccentricity, 2e-3);
        }

        [Test]
        public void PausedTimeChangesNothing()
        {
            CelestialBody s, e;
            SimulationWorld w = TwoBody(out s, out e);
            Vec3d before = e.Position;
            w.Advance(0.0);
            Assert.AreEqual(before.x, e.Position.x);
            Assert.AreEqual(before.y, e.Position.y);
        }

        [Test]
        public void DoublingStarMassDoublesPull()
        {
            CelestialBody s, e;
            SimulationWorld w = TwoBody(out s, out e);
            Vec3d v0 = e.Velocity;
            w.Advance(10.0);
            double dv1 = (e.Velocity - v0).Magnitude;
            s.Mass *= 2.0;
            v0 = e.Velocity;
            w.Advance(10.0);
            Assert.AreEqual(2.0, (e.Velocity - v0).Magnitude / dv1, 0.01);
        }

        [Test]
        public void ElementsRoundTrip()
        {
            double mu = PhysicalConstants.G * PhysicalConstants.SolarMass;
            Vec3d r, v;
            OrbitalMechanics.ToState(1.5 * PhysicalConstants.AU, 0.4, 0.7, 1.1, 2.2, 3.3, mu, out r, out v);
            OrbitalElements el = OrbitalMechanics.FromState(r, v, mu);
            Assert.AreEqual(0.4, el.Eccentricity, 1e-9);
            Assert.AreEqual(0.7, el.Inclination, 1e-9);
            Assert.AreEqual(1.1, el.LongitudeOfAscendingNode, 1e-9);
            Assert.AreEqual(2.2, el.ArgumentOfPeriapsis, 1e-9);
            Assert.AreEqual(3.3, el.TrueAnomaly, 1e-9);
        }

        [Test]
        public void CollisionConservesMassAndMomentum()
        {
            SimulationWorld w = new SimulationWorld();
            w.Settings.MaxAdvanceMilliseconds = 0.0;
            CelestialBody planet = BodyFactory.CreatePlanet("P", PlanetClass.Rocky, 1.0);
            CelestialBody rock = BodyFactory.CreateAsteroid("A", 1.57e15);
            rock.Position = new Vec3d(1.2e8, 4e6, 0);
            rock.Velocity = new Vec3d(-2e4, 0, 0);
            w.Add(planet);
            w.Add(rock);
            double mass = w.TotalMass();
            Vec3d momentum = w.TotalMomentum();
            int hits = 0;
            w.CollisionOccurred += ev => hits++;
            w.Advance(20000.0);
            Assert.AreEqual(1, hits);
            Assert.AreEqual(1, w.Bodies.Count);
            Assert.AreEqual(mass, w.TotalMass(), mass * 1e-12);
            Assert.Less((w.TotalMomentum() - momentum).Magnitude, momentum.Magnitude * 1e-9);
        }

        [Test]
        public void BlackHoleStaysABlackHoleAfterSwallowingAStar()
        {
            SimulationWorld w = new SimulationWorld();
            CelestialBody hole = w.Add(BodyFactory.CreateBlackHole("H", 0.5));
            CelestialBody star = BodyFactory.CreateStar("S", 2.0);
            star.Position = new Vec3d(star.Radius * 0.5, 0, 0);
            w.Add(star);
            w.Advance(1.0);
            Assert.AreEqual(1, w.Bodies.Count);
            Assert.AreEqual(BodyKind.BlackHole, w.Bodies[0].Kind);
            Assert.AreEqual(BodyFactory.SchwarzschildRadius(w.Bodies[0].Mass), w.Bodies[0].Radius, 1.0);
            Assert.AreEqual(hole.Id, w.Bodies[0].Id);
        }

        [Test]
        public void SolarSystemHierarchyIsMoonEarthSun()
        {
            SimulationWorld w = PresetLibrary.Find("solar").Build();
            int[] parents = OrbitalMechanics.ResolveParents(w.Bodies);
            for (int i = 0; i < w.Bodies.Count; i++)
            {
                if (w.Bodies[i].Name == "Moon") Assert.AreEqual("Earth", w.Bodies[parents[i]].Name);
                if (w.Bodies[i].Name == "Earth") Assert.AreEqual("Sun", w.Bodies[parents[i]].Name);
            }
        }

        [Test]
        public void ExpandedSolarSystemIncludesDwarfsMoonsAndAsteroidBelt()
        {
            SimulationWorld w = PresetLibrary.Find("solar").Build();
            Assert.GreaterOrEqual(w.Bodies.Count, 45);
            string[] required = { "Ceres", "Haumea", "Makemake", "Eris", "Gonggong", "Quaoar", "Orcus", "Sedna",
                                  "Phobos", "Deimos", "Io", "Europa", "Ganymede", "Callisto", "Titan", "Triton", "Charon" };
            for (int i = 0; i < required.Length; i++)
            {
                string name = required[i];
                Assert.IsTrue(w.Bodies.Exists(b => b.Name == name), "Missing " + name);
            }
            Assert.IsTrue(w.Bodies.Exists(b => b.Name == "Earth" && b.TextureKey == "earth"));
            Assert.IsTrue(w.Bodies.Exists(b => b.Name == "Saturn" && b.TextureKey == "saturn"));
        }

        [Test]
        public void DwarfPlanetsAreAvailableInObjectLibrary()
        {
            string[] ids = { "ceres", "pluto", "eris", "haumea", "makemake", "gonggong", "quaoar", "sedna", "orcus" };
            for (int i = 0; i < ids.Length; i++)
            {
                ObjectTemplate t = ObjectTemplates.Find(ids[i]);
                Assert.IsNotNull(t, "Missing object template " + ids[i]);
                CelestialBody b = t.Create();
                Assert.AreEqual(BodyKind.DwarfPlanet, b.Kind);
                Assert.IsNotEmpty(b.TextureKey);
            }
        }

        [Test]
        public void ObjectLibraryIncludesNamedMoonsAsteroidsAndComets()
        {
            Assert.GreaterOrEqual(ObjectTemplates.All.Length, 60);
            Assert.AreEqual(BodyKind.Moon, ObjectTemplates.Find("titan").Create().Kind);
            Assert.AreEqual(BodyKind.Asteroid, ObjectTemplates.Find("vesta").Create().Kind);
            Assert.AreEqual(BodyKind.Comet, ObjectTemplates.Find("67p").Create().Kind);
        }

        [Test]
        public void EveryPresetBuildsAndRuns()
        {
            foreach (PresetInfo p in PresetLibrary.All)
            {
                SimulationWorld w = p.Build();
                Assert.Greater(w.Bodies.Count, 1, p.Id);
                w.Settings.MaxAdvanceMilliseconds = 0.0;
                w.Advance(3600.0);
                foreach (CelestialBody b in w.Bodies) Assert.IsTrue(b.Position.IsFinite && b.Velocity.IsFinite, p.Id + " " + b.Name);
            }
        }

        [Test]
        public void SurfaceAndBlackHoleImagesGenerate()
        {
            SurfaceJob job = new SurfaceJob(new SurfaceRequest { Class = PlanetClass.EarthLike, Width = 64, NightLights = true });
            job.Run();
            Assert.IsTrue(job.Done && !job.Failed);
            Assert.AreEqual(64 * 32 * 4, job.Albedo.Length);
            BlackHoleImageJob hole = new BlackHoleImageJob(32);
            hole.Run();
            Assert.IsTrue(hole.Done && !hole.Failed);
        }
    }
}
