using System;

namespace Cosmos.Simulation
{
    public sealed class PresetInfo
    {
        public string Id;
        public string Title;
        public string Summary;
        public string TryThis;
        public double DefaultSpeed;    // simulated seconds per real second
        public string FocusName;       // body to focus at start ("" = frame everything)
        public double ViewDistance;    // camera distance in metres when a body is focused (0 = automatic)
        public Func<SimulationWorld> Build;

        public PresetInfo(string id, string title, string summary, string tryThis, double speed, string focus, double viewDistance, Func<SimulationWorld> build)
        {
            Id = id; Title = title; Summary = summary; TryThis = tryThis; DefaultSpeed = speed;
            FocusName = focus; ViewDistance = viewDistance; Build = build;
        }
    }

    /// <summary>
    /// Playable starting scenarios. Real-world data: IAU/JPL physical values and the JPL "approximate positions" mean
    /// Keplerian elements at J2000 (not a precision ephemeris). Every preset includes a star so bodies are lit.
    /// </summary>
    public static class PresetLibrary
    {
        const double G = PhysicalConstants.G;
        const double AU = PhysicalConstants.AU;
        const double D2R = PhysicalConstants.DegToRad;

        public static readonly PresetInfo[] All = new PresetInfo[]
        {
            new PresetInfo("solar", "Solar System",
                "The Sun, eight planets, the Moon and Pluto at their approximate J2000 positions.",
                "Speed time up and watch the planets orbit. Double Jupiter's mass (Physical tab) and see how the others react. Select any planet to edit it.",
                1e6, "", 2.4e12, BuildSolarSystem),
            new PresetInfo("earthmoon", "Earth and Moon",
                "Sun, Earth and the Moon. Zoom into Earth to see clouds, city lights and the Moon's orbit.",
                "Watch the Moon's shadow and Earth's shadow cross each other's surface. Change the Moon's speed with Motion > Circularize or Reverse.",
                1e5, "Earth", 1.3e9, BuildEarthMoon),
            new PresetInfo("nomoon", "Earth Without Its Moon",
                "Sun and Earth only, for comparison with the previous scenario.",
                "Add a Moon from the library and see how it orbits. This model does not simulate tides or changes in Earth's axial tilt.",
                1e5, "Earth", 3.0e7, BuildEarthNoMoon),
            new PresetInfo("binary", "Binary Star System",
                "Two stars orbit each other with two planets circling both (circumbinary orbits).",
                "Can a planet orbit two stars? Move the inner planet closer and watch when its orbit stops being stable. Orbit lines are drawn around the heavier star only.",
                1e5, "", 0.0, BuildBinary),
            new PresetInfo("trappist", "Red Dwarf Resonance Chain",
                "A TRAPPIST-1-like system: a cool red dwarf and seven Earth-sized planets in a tight chain.",
                "Planet data are approximate published values; surface looks and spin are illustrative. Increase one planet's mass and see the chain shift.",
                3e4, "", 0.0, BuildTrappist),
            new PresetInfo("jupiter", "Gas Giant and Galilean Moons",
                "Jupiter with Io, Europa, Ganymede and Callisto. Their periods are close to a 1:2:4 resonance.",
                "Watch Io, Europa and Ganymede line up and drift. Add a moon of your own in a stable orbit.",
                1e4, "Jupiter", 5.0e9, BuildJupiter),
            new PresetInfo("rogue", "Rogue Planet Flyby",
                "A Jupiter-mass rogue planet sweeps through the inner Solar System. Close flybys are chaotic.",
                "In the reference run Earth is thrown into a wider, more eccentric orbit. Change the rogue's velocity or mass (Motion tab) and compare outcomes.",
                2e6, "", 0.0, BuildRogue),
            new PresetInfo("impact", "Asteroid Impact",
                "A 5 km-radius asteroid is heading for Earth at about 20 km/s.",
                "Watch the collision. In this version the two bodies merge with mass and momentum conserved; craters, debris and fragmentation arrive in Phase 2.",
                50.0, "Earth", 4.0e7, BuildImpact),
            new PresetInfo("blackhole", "Black Hole Encounter",
                "A 10-solar-mass black hole with a Sun-like companion, a planet around the star and an outer gas giant.",
                "Drag to see the lensed disk from above and below. Stop the companion (Tools > Stop) and watch it fall in.",
                1e5, "Stellar black hole", 1.25e6, BuildBlackHole),
            new PresetInfo("sgra", "Galactic Centre",
                "Sagittarius A*, the Milky Way's 4-million-solar-mass black hole, with stars on tight orbits, including an S2-like star.",
                "The S2-like star takes about 16 years per orbit and races through its closest point. Double the black hole's mass and compare.",
                1e7, "", 6.0e14, BuildGalacticCentre),
        };

        public static PresetInfo Find(string id)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].Id == id) return All[i];
            return null;
        }

        public static SimulationWorld CreateEmpty()
        {
            SimulationWorld w = new SimulationWorld();
            w.Name = "New Simulation";
            return w;
        }

        // ------------------------------------------------------------------ helpers

        static void PlaceKeplerian(CelestialBody child, CelestialBody parent, double aMeters, double e, double incDeg, double raanDeg, double argpDeg, double meanAnomalyDeg)
        {
            PlaceKeplerian(child, parent.Position, parent.Velocity, parent.Mass, aMeters, e, incDeg, raanDeg, argpDeg, meanAnomalyDeg);
            child.ParentHintId = parent.Id;
        }

        static void PlaceKeplerian(CelestialBody child, Vec3d parentPos, Vec3d parentVel, double parentMass,
                                   double aMeters, double e, double incDeg, double raanDeg, double argpDeg, double meanAnomalyDeg)
        {
            double mu = G * (parentMass + child.Mass);
            double nu = OrbitalMechanics.MeanToTrue(meanAnomalyDeg * D2R, e);
            Vec3d r, v;
            OrbitalMechanics.ToState(aMeters, e, incDeg * D2R, raanDeg * D2R, argpDeg * D2R, nu, mu, out r, out v);
            child.Position = parentPos + r;
            child.Velocity = parentVel + v;
        }

        /// <summary>JPL table form: a [AU], e, i, L (mean longitude), varpi (longitude of perihelion), Omega, all degrees.</summary>
        static CelestialBody AddJ2000(SimulationWorld w, CelestialBody sun, CelestialBody b,
                                      double aAU, double e, double iDeg, double lDeg, double varpiDeg, double omegaDeg)
        {
            PlaceKeplerian(b, sun, aAU * AU, e, iDeg, omegaDeg, varpiDeg - omegaDeg, lDeg - varpiDeg);
            return w.Add(b);
        }

        static CelestialBody Real(string name, BodyKind kind, PlanetClass cls, double massKg, double radiusM, double rotHours,
                                  double tiltDeg, double albedo, int variant, int seed, float glow, Rgb glowColor)
        {
            CelestialBody b = new CelestialBody();
            b.Name = name; b.Kind = kind; b.Class = cls; b.Mass = massKg; b.Radius = radiusM;
            b.RotationPeriod = rotHours * 3600.0; b.AxialTiltDegrees = tiltDeg;
            b.AppearanceVariant = variant; b.AppearanceSeed = seed;
            BodyFactory.ApplyClassLook(b);
            b.Albedo = albedo; b.AtmosphereGlow = glow; b.AtmosphereColor = glowColor;
            return b;
        }

        static CelestialBody RealSun()
        {
            CelestialBody s = new CelestialBody();
            s.Name = "Sun"; s.Kind = BodyKind.Star; s.Stage = StarStage.MainSequence;
            s.Mass = 1.98847e30; s.Radius = 6.957e8; s.Luminosity = 3.828e26; s.Temperature = 5772.0;
            s.RotationPeriod = 25.05 * PhysicalConstants.SecondsPerDay; s.AxialTiltDegrees = 7.25;
            s.AgeYears = 4.6e9; s.AppearanceSeed = 7; s.Albedo = 0.0;
            return s;
        }

        static CelestialBody RealEarth()
        {
            CelestialBody e = Real("Earth", BodyKind.Planet, PlanetClass.EarthLike, 5.9722e24, 6.371e6, 23.9345, 23.44, 0.306, 0, 3, 0.95f, new Rgb(0.32f, 0.55f, 1.0f));
            e.NightLights = 1f; e.CloudCover = 0.55f; e.TextureKey = "earth";
            return e;
        }

        static CelestialBody RealMoon()
        {
            CelestialBody m = Real("Moon", BodyKind.Moon, PlanetClass.Rocky, 7.342e22, 1.7374e6, 655.72, 1.54, 0.11, 1, 5, 0f, new Rgb(0.6f, 0.6f, 0.65f));
            m.TextureKey = "moon";
            return m;
        }

        static SimulationWorld Finish(SimulationWorld w)
        {
            w.RecenterToBarycenter();
            w.ResetClock();
            return w;
        }

        // ------------------------------------------------------------------ presets

        static SimulationWorld BuildSolarSystem()
        {
            SimulationWorld w = new SimulationWorld();
            w.Name = "Solar System";
            CelestialBody sun = w.Add(RealSun());

            AddJ2000(w, sun, Real("Mercury", BodyKind.Planet, PlanetClass.Rocky, 3.3011e23, 2.4397e6, 1407.6, 0.034, 0.088, 0, 11, 0f, new Rgb(0.6f, 0.6f, 0.65f)),
                0.38709927, 0.20563593, 7.00497902, 252.25032350, 77.45779628, 48.33076593);
            AddJ2000(w, sun, Real("Venus", BodyKind.Planet, PlanetClass.Desert, 4.8675e24, 6.0518e6, -5832.5, 177.36, 0.76, 1, 13, 0.55f, new Rgb(1.0f, 0.88f, 0.6f)),
                0.72333566, 0.00677672, 3.39467605, 181.97909950, 131.60246718, 76.67984255);

            CelestialBody earth = AddJ2000(w, sun, RealEarth(),
                1.00000261, 0.01671123, -0.00001531, 100.46457166, 102.93768193, 0.0);
            CelestialBody moon = RealMoon();
            PlaceKeplerian(moon, earth, 3.844e8, 0.0549, 5.145, 125.08, 318.15, 135.27);
            w.Add(moon);

            CelestialBody mars = Real("Mars", BodyKind.Planet, PlanetClass.Desert, 6.4171e23, 3.3895e6, 24.6229, 25.19, 0.25, 0, 17, 0.2f, new Rgb(1.0f, 0.70f, 0.50f));
            mars.CloudCover = 0.08f; mars.TextureKey = "mars";
            AddJ2000(w, sun, mars, 1.52371034, 0.09339410, 1.84969142, -4.55343205, -23.94362959, 49.55953891);

            CelestialBody jup = Real("Jupiter", BodyKind.Planet, PlanetClass.GasGiant, 1.89813e27, 6.9911e7, 9.925, 3.13, 0.503, 0, 19, 0.35f, new Rgb(0.95f, 0.80f, 0.60f));
            jup.TextureKey = "jupiter";
            AddJ2000(w, sun, jup, 5.20288700, 0.04838624, 1.30439695, 34.39644051, 14.72847983, 100.47390909);

            CelestialBody sat = Real("Saturn", BodyKind.Planet, PlanetClass.GasGiant, 5.6834e26, 5.8232e7, 10.656, 26.73, 0.342, 1, 23, 0.35f, new Rgb(0.95f, 0.85f, 0.62f));
            sat.RingInner = 1.24f; sat.RingOuter = 2.27f; sat.RingOpacity = 0.95f; sat.TextureKey = "saturn";
            AddJ2000(w, sun, sat, 9.53667594, 0.05386179, 2.48599187, 49.95424423, 92.59887831, 113.66242448);

            CelestialBody ura = Real("Uranus", BodyKind.Planet, PlanetClass.IceGiant, 8.6810e25, 2.5362e7, -17.24, 97.77, 0.30, 0, 29, 0.65f, new Rgb(0.55f, 0.85f, 0.90f));
            ura.RingInner = 1.65f; ura.RingOuter = 2.0f; ura.RingOpacity = 0.15f;
            AddJ2000(w, sun, ura, 19.18916464, 0.04725744, 0.77263783, 313.23810451, 170.95427630, 74.01692503);

            AddJ2000(w, sun, Real("Neptune", BodyKind.Planet, PlanetClass.IceGiant, 1.02413e26, 2.4622e7, 16.11, 28.32, 0.29, 1, 31, 0.7f, new Rgb(0.30f, 0.50f, 1.0f)),
                30.06992276, 0.00859048, 1.77004347, -55.12002969, 44.96476227, 131.78422574);

            AddJ2000(w, sun, Real("Pluto", BodyKind.DwarfPlanet, PlanetClass.Frozen, 1.303e22, 1.1883e6, -153.29, 122.53, 0.72, 1, 37, 0.05f, new Rgb(0.8f, 0.75f, 0.7f)),
                39.48211675, 0.24882730, 17.14001206, 238.92903833, 224.06891629, 110.30393684);

            return Finish(w);
        }

        static SimulationWorld BuildEarthMoon()
        {
            SimulationWorld w = new SimulationWorld();
            w.Name = "Earth and Moon";
            CelestialBody sun = w.Add(RealSun());
            CelestialBody earth = AddJ2000(w, sun, RealEarth(), 1.00000261, 0.01671123, -0.00001531, 100.46457166, 102.93768193, 0.0);
            CelestialBody moon = RealMoon();
            PlaceKeplerian(moon, earth, 3.844e8, 0.0549, 5.145, 125.08, 318.15, 135.27);
            w.Add(moon);
            return Finish(w);
        }

        static SimulationWorld BuildEarthNoMoon()
        {
            SimulationWorld w = new SimulationWorld();
            w.Name = "Earth Without Its Moon";
            CelestialBody sun = w.Add(RealSun());
            AddJ2000(w, sun, RealEarth(), 1.00000261, 0.01671123, -0.00001531, 100.46457166, 102.93768193, 0.0);
            return Finish(w);
        }

        static SimulationWorld BuildBinary()
        {
            SimulationWorld w = new SimulationWorld();
            w.Name = "Binary Star System";
            CelestialBody a = BodyFactory.CreateStar("Alpha", 1.0);
            CelestialBody b = BodyFactory.CreateStar("Beta", 0.6);
            double mTot = a.Mass + b.Mass;
            double sep = 0.3 * AU;
            double vRel = Math.Sqrt(G * mTot / sep);
            a.Position = new Vec3d(-sep * b.Mass / mTot, 0.0, 0.0);
            b.Position = new Vec3d(sep * a.Mass / mTot, 0.0, 0.0);
            a.Velocity = new Vec3d(0.0, -vRel * b.Mass / mTot, 0.0);
            b.Velocity = new Vec3d(0.0, vRel * a.Mass / mTot, 0.0);
            w.Add(a); w.Add(b);

            CelestialBody p1 = Real("Tatooine-like", BodyKind.Planet, PlanetClass.EarthLike, 5.9722e24, 6.371e6, 24.0, 23.4, 0.3, 2, 41, 0.9f, new Rgb(0.32f, 0.55f, 1.0f));
            PlaceKeplerian(p1, Vec3d.Zero, Vec3d.Zero, mTot, 1.5 * AU, 0.02, 0.0, 0.0, 0.0, 40.0);
            p1.ParentHintId = a.Id;
            w.Add(p1);
            CelestialBody p2 = Real("Gas giant", BodyKind.Planet, PlanetClass.GasGiant, 3.0e27, 7.0e7, 10.0, 5.0, 0.5, 0, 43, 0.4f, new Rgb(0.95f, 0.80f, 0.60f));
            PlaceKeplerian(p2, Vec3d.Zero, Vec3d.Zero, mTot, 4.5 * AU, 0.03, 0.5, 0.0, 0.0, 200.0);
            p2.ParentHintId = a.Id;
            w.Add(p2);
            return Finish(w);
        }

        static SimulationWorld BuildTrappist()
        {
            SimulationWorld w = new SimulationWorld();
            w.Name = "Red Dwarf Resonance Chain";
            CelestialBody star = BodyFactory.CreateStar("TRAPPIST-1-like star", 0.0898);
            star.Radius = 0.1192 * PhysicalConstants.SolarRadius;
            star.Luminosity = 5.53e-4 * PhysicalConstants.SolarLuminosity;
            star.Temperature = 2566.0;
            star.AgeYears = 7.6e9;
            w.Add(star);

            // name, period (days), mass (Earth), radius (Earth), class, mean anomaly (deg)
            object[][] data = new object[][]
            {
                new object[] { "b", 1.510826, 1.374, 1.116, PlanetClass.Lava, 10.0 },
                new object[] { "c", 2.421937, 1.308, 1.097, PlanetClass.Volcanic, 80.0 },
                new object[] { "d", 4.049219, 0.388, 0.788, PlanetClass.Desert, 150.0 },
                new object[] { "e", 6.101013, 0.692, 0.920, PlanetClass.EarthLike, 220.0 },
                new object[] { "f", 9.207540, 1.039, 1.045, PlanetClass.Ocean, 290.0 },
                new object[] { "g", 12.352446, 1.321, 1.129, PlanetClass.Ocean, 340.0 },
                new object[] { "h", 18.772866, 0.326, 0.755, PlanetClass.Frozen, 60.0 },
            };
            for (int i = 0; i < data.Length; i++)
            {
                object[] d = data[i];
                CelestialBody p = BodyFactory.CreatePlanet("TRAPPIST-1" + (string)d[0] + "-like", (PlanetClass)d[4], (double)d[2]);
                p.Radius = (double)d[3] * PhysicalConstants.EarthRadius;
                double period = (double)d[1] * PhysicalConstants.SecondsPerDay;
                p.RotationPeriod = period;                       // assumed tidally locked (illustrative)
                double mu = G * (star.Mass + p.Mass);
                double a = Math.Pow(mu * period * period / (4.0 * Math.PI * Math.PI), 1.0 / 3.0);
                PlaceKeplerian(p, star, a, 0.005, 0.0, 0.0, 0.0, (double)d[5]);
                w.Add(p);
            }
            return Finish(w);
        }

        static SimulationWorld BuildJupiter()
        {
            SimulationWorld w = new SimulationWorld();
            w.Name = "Gas Giant and Galilean Moons";
            CelestialBody sun = w.Add(RealSun());
            CelestialBody jup = Real("Jupiter", BodyKind.Planet, PlanetClass.GasGiant, 1.89813e27, 6.9911e7, 9.925, 3.13, 0.503, 0, 19, 0.35f, new Rgb(0.95f, 0.80f, 0.60f));
            jup.TextureKey = "jupiter";
            AddJ2000(w, sun, jup, 5.20288700, 0.04838624, 1.30439695, 34.39644051, 14.72847983, 100.47390909);

            // name, mass kg, radius m, a m, e, i deg, mean longitude deg (Io, Europa, Ganymede start with Laplace angle = 180 deg)
            object[][] moons = new object[][]
            {
                new object[] { "Io", 8.9319e22, 1.8216e6, 4.218e8, 0.0041, 0.04, 0.0, PlanetClass.Volcanic, 1 },
                new object[] { "Europa", 4.7998e22, 1.5608e6, 6.711e8, 0.0094, 0.47, 0.0, PlanetClass.Frozen, 0 },
                new object[] { "Ganymede", 1.4819e23, 2.6312e6, 1.0704e9, 0.0013, 0.20, 90.0, PlanetClass.Rocky, 3 },
                new object[] { "Callisto", 1.0759e23, 2.4103e6, 1.8827e9, 0.0074, 0.19, 200.0, PlanetClass.Rocky, 2 },
            };
            for (int i = 0; i < moons.Length; i++)
            {
                object[] d = moons[i];
                CelestialBody m = BodyFactory.CreateMoon((string)d[0], (PlanetClass)d[7], 1.0);
                m.Mass = (double)d[1]; m.Radius = (double)d[2]; m.AppearanceVariant = (int)d[8];
                m.AtmosphereGlow = 0f;
                PlaceKeplerian(m, jup, (double)d[3], (double)d[4], (double)d[5], 0.0, 0.0, (double)d[6]);
                double period = 2.0 * Math.PI * Math.Sqrt(Math.Pow((double)d[3], 3.0) / (G * (jup.Mass + m.Mass)));
                m.RotationPeriod = period;                       // tidally locked
                w.Add(m);
            }
            return Finish(w);
        }

        static SimulationWorld BuildRogue()
        {
            SimulationWorld w = new SimulationWorld();
            w.Name = "Rogue Planet Flyby";
            CelestialBody sun = w.Add(RealSun());
            AddJ2000(w, sun, RealEarth(), 1.00000261, 0.01671123, -0.00001531, 100.46457166, 102.93768193, 0.0);
            CelestialBody mars = Real("Mars", BodyKind.Planet, PlanetClass.Desert, 6.4171e23, 3.3895e6, 24.6229, 25.19, 0.25, 0, 17, 0.2f, new Rgb(1.0f, 0.70f, 0.50f));
            AddJ2000(w, sun, mars, 1.52371034, 0.09339410, 1.84969142, -4.55343205, -23.94362959, 49.55953891);
            CelestialBody jup = Real("Jupiter", BodyKind.Planet, PlanetClass.GasGiant, 1.89813e27, 6.9911e7, 9.925, 3.13, 0.503, 0, 19, 0.35f, new Rgb(0.95f, 0.80f, 0.60f));
            AddJ2000(w, sun, jup, 5.20288700, 0.04838624, 1.30439695, 34.39644051, 14.72847983, 100.47390909);

            CelestialBody rogue = BodyFactory.CreatePlanet("Rogue Planet", PlanetClass.GasGiant, 318.0);
            rogue.AppearanceVariant = 2;
            rogue.Position = new Vec3d(25.0 * AU, 1.5 * AU, 0.0);
            rogue.Velocity = new Vec3d(-10000.0, 0.0, 0.0);
            w.Add(rogue);
            return Finish(w);
        }

        static SimulationWorld BuildBlackHole()
        {
            SimulationWorld w = new SimulationWorld();
            w.Name = "Black Hole Encounter";
            CelestialBody hole = BodyFactory.CreateBlackHole("Stellar black hole", 10.0);
            w.Add(hole);
            CelestialBody star = BodyFactory.CreateStar("Companion star", 1.0);
            PlaceKeplerian(star, hole, 0.5 * AU, 0.02, 0.0, 0.0, 0.0, 30.0);
            w.Add(star);
            CelestialBody planet = Real("Companion planet", BodyKind.Planet, PlanetClass.EarthLike, 5.9722e24, 6.371e6, 24.0, 23.4, 0.3, 0, 51, 0.9f, new Rgb(0.32f, 0.55f, 1.0f));
            PlaceKeplerian(planet, star, 0.05 * AU, 0.01, 0.0, 0.0, 0.0, 90.0);
            w.Add(planet);
            CelestialBody giant = BodyFactory.CreatePlanet("Outer giant", PlanetClass.GasGiant, 200.0);
            PlaceKeplerian(giant, hole.Position, hole.Velocity, hole.Mass + star.Mass, 3.0 * AU, 0.05, 2.0, 0.0, 0.0, 200.0);
            giant.ParentHintId = hole.Id;
            w.Add(giant);
            return Finish(w);
        }

        static SimulationWorld BuildGalacticCentre()
        {
            SimulationWorld w = new SimulationWorld();
            w.Name = "Galactic Centre";
            CelestialBody hole = BodyFactory.CreateBlackHole("Sagittarius A*", 4.15e6);
            w.Add(hole);
            CelestialBody s2 = BodyFactory.CreateStar("S2-like star", 14.0);
            PlaceKeplerian(s2, hole, 1025.0 * AU, 0.884, 134.0, 228.0, 66.0, 340.0);
            w.Add(s2);
            CelestialBody sa = BodyFactory.CreateStar("Inner star", 8.0);
            PlaceKeplerian(sa, hole, 600.0 * AU, 0.55, 40.0, 10.0, 100.0, 120.0);
            w.Add(sa);
            CelestialBody sb = BodyFactory.CreateStar("Outer star", 11.0);
            PlaceKeplerian(sb, hole, 1600.0 * AU, 0.35, 90.0, 120.0, 200.0, 230.0);
            w.Add(sb);
            return Finish(w);
        }

        static SimulationWorld BuildImpact()
        {
            SimulationWorld w = new SimulationWorld();
            w.Name = "Asteroid Impact";
            CelestialBody sun = w.Add(RealSun());
            CelestialBody earth = AddJ2000(w, sun, RealEarth(), 1.00000261, 0.01671123, -0.00001531, 100.46457166, 102.93768193, 0.0);
            CelestialBody rock = BodyFactory.CreateAsteroid("Impactor", 1.57e15);
            rock.Position = earth.Position + new Vec3d(1.2e8, 4.0e6, 0.0);
            rock.Velocity = earth.Velocity + new Vec3d(-2.0e4, 0.0, 0.0);
            w.Add(rock);
            return Finish(w);
        }
    }
}
