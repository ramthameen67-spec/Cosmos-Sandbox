using System;
using System.Collections.Generic;
using Cosmos.Procedural;
using Cosmos.Simulation;
using NUnit.Framework;

namespace Cosmos.Tests
{
    public class CinematicTests
    {
        [Test]
        public void SubjectsPutTheSelectionFirstThenTheShowstoppers()
        {
            SimulationWorld w = PresetLibrary.Find("solar").Build();
            CelestialBody mars = w.Bodies.Find(b => b.Name == "Mars");
            List<int> ids = CinematicPlanner.Subjects(w, mars.Id);
            Assert.AreEqual(mars.Id, ids[0]);
            Assert.IsTrue(w.Get(ids[1]).IsStar);
            Assert.AreEqual("Saturn", w.Get(ids[2]).Name);       // rings
            Assert.AreEqual(CinematicPlanner.MaxSubjects, ids.Count);
            Assert.AreEqual(ids.Count, new HashSet<int>(ids).Count);
            Assert.AreEqual(w.Bodies.Count > 8 ? 8 : w.Bodies.Count, CinematicPlanner.Subjects(w, -1).Count);
        }

        [Test]
        public void ShotsStayOutsideTheBodyAndSeeItsLitSide()
        {
            SimulationWorld w = PresetLibrary.Find("solar").Build();
            CelestialBody sun = w.Bodies.Find(b => b.IsStar);
            CelestialBody earth = w.Bodies.Find(b => b.Name == "Earth");
            for (int i = 0; i < 10; i++)
            {
                CinematicShot s = CinematicPlanner.Shot(w, earth.Id, i);
                Assert.Greater(s.Distance * Math.Min(1.0, s.Dolly), earth.Radius * 1.25);
                Assert.Less(Math.Abs(s.Pitch + s.PitchDrift), 1.5);
                double light = Math.Atan2(sun.Position.y - earth.Position.y, sun.Position.x - earth.Position.x);
                double off = Math.Abs(Math.IEEERemainder(s.Yaw - light, 2.0 * Math.PI));
                Assert.Greater(off, 0.5);     // never flat front lighting...
                Assert.Less(off, 2.4);        // ...and never only the night side
            }
            Assert.AreEqual(-1, CinematicPlanner.Shot(w, 999999, 0).BodyId);
        }

        [Test]
        public void FadesFromAndToBlack()
        {
            Assert.AreEqual(1.0, CinematicPlanner.FadeAlpha(0f, 9f), 1e-5);
            Assert.AreEqual(0.0, CinematicPlanner.FadeAlpha(4.5f, 9f), 1e-5);
            Assert.AreEqual(1.0, CinematicPlanner.FadeAlpha(9f, 9f), 1e-5);
        }

        [Test]
        public void ThumbnailsCropToFillAndAverage()
        {
            // 8x2 source: left and right thirds black, middle white; a 4x2 (2:1) output keeps only the middle half.
            byte[] src = new byte[8 * 2 * 4];
            for (int y = 0; y < 2; y++)
                for (int x = 0; x < 8; x++)
                {
                    int i = (y * 8 + x) * 4;
                    byte v = (byte)(x >= 2 && x < 6 ? 255 : 0);
                    src[i] = src[i + 1] = src[i + 2] = v;
                    src[i + 3] = 255;
                }
            byte[] dst = ImageResize.Cover(src, 8, 2, 4, 2);
            for (int i = 0; i < dst.Length; i++) Assert.AreEqual(255, (int)dst[i]);
            byte[] half = ImageResize.Cover(src, 8, 2, 4, 1);
            Assert.AreEqual(16, half.Length);
            Assert.AreEqual(0, (int)half[0]);
            Assert.AreEqual(255, (int)half[4]);
        }
    }
}
