using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Cosmos.Simulation;
using Cosmos.Simulation.Persistence;
using NUnit.Framework;

namespace Cosmos.Tests
{
    public class SaveAndUndoTests
    {
        static SaveData DataFor(SimulationWorld w)
        {
            return new SaveData { Name = "Test", World = WorldSnapshot.Capture(w), Speed = 3600.0, Paused = true, PhysicsAccuracy = 2,
                Collisions = false, MaxBodies = 300, SelectedId = 2, FollowId = 3, CameraFocus = new Vec3d(1, -2, 3.5),
                CameraDistance = 4.2e9, CameraYaw = 0.7f, CameraPitch = -0.3f, PresetId = "solar" };
        }

        static SimulationWorld Solar()
        {
            SimulationWorld w = PresetLibrary.Find("solar").Build();
            w.Settings.MaxAdvanceMilliseconds = 0.0;
            w.Advance(3.0 * PhysicalConstants.SecondsPerDay);
            return w;
        }

        static SaveData RoundTrip(SaveData d)
        {
            DecodeResult r = SaveCodec.Decode(SaveCodec.Encode(d));
            Assert.IsTrue(r.Ok, r.Error);
            Assert.AreEqual(0, r.Warnings.Count);
            return r.Data;
        }

        static void AssertSameBody(CelestialBody a, CelestialBody b)
        {
            foreach (FieldInfo f in typeof(CelestialBody).GetFields(BindingFlags.Public | BindingFlags.Instance))
                Assert.AreEqual(f.GetValue(a), f.GetValue(b), f.Name);
        }

        [Test]
        public void EveryBodyFieldSurvivesASave()
        {
            CelestialBody b = new CelestialBody();
            int k = 1;
            foreach (FieldInfo f in typeof(CelestialBody).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                k++;
                Type t = f.FieldType;
                if (t == typeof(int)) f.SetValue(b, 40 + k);
                else if (t == typeof(double)) f.SetValue(b, 0.01 * k + 1.0 / 3.0);
                else if (t == typeof(float)) f.SetValue(b, 0.01f * k);
                else if (t == typeof(string)) f.SetValue(b, "Zürich \"Ω\" \\ \n " + k);
                else if (t == typeof(Vec3d)) f.SetValue(b, new Vec3d(1.0 / 7.0 * k, -2e11 / 3.0, 5e-3));
                else if (t == typeof(Rgb)) f.SetValue(b, new Rgb(0.1f, 0.2f, 0.3f));
                else if (t == typeof(BodyKind)) f.SetValue(b, BodyKind.Moon);
                else if (t == typeof(PlanetClass)) f.SetValue(b, PlanetClass.Lava);
                else if (t == typeof(StarStage)) f.SetValue(b, StarStage.RedGiant);
                else Assert.IsTrue(false, "Add " + f.Name + " (" + t.Name + ") to SaveCodec and to this test");
            }
            b.Albedo = 0.55;      // the loader clamps albedo to 0..1
            SaveData d = new SaveData();
            d.World.Bodies.Add(b);
            AssertSameBody(b, RoundTrip(d).World.Bodies[0]);
        }

        [Test]
        public void SolarSystemAndSettingsRoundTripExactly()
        {
            SimulationWorld w = Solar();
            SaveData d = DataFor(w), back = RoundTrip(d);
            Assert.AreEqual(w.Bodies.Count, back.World.Bodies.Count);
            for (int i = 0; i < w.Bodies.Count; i++) AssertSameBody(w.Bodies[i], back.World.Bodies[i]);
            Assert.AreEqual(w.SimTime, back.World.SimTime);
            Assert.AreEqual(3600.0, back.Speed);
            Assert.AreEqual(true, back.Paused);
            Assert.AreEqual(2, back.PhysicsAccuracy);
            Assert.AreEqual(false, back.Collisions);
            Assert.AreEqual(300, back.MaxBodies);
            Assert.AreEqual(2, back.SelectedId);
            Assert.AreEqual(3, back.FollowId);
            Assert.AreEqual(4.2e9, back.CameraDistance);
            Assert.AreEqual(1.0, back.CameraFocus.x);
            Assert.AreEqual(0.7f, back.CameraYaw);
            Assert.AreEqual("solar", back.PresetId);
        }

        [Test]
        public void LoadedSimulationContinuesIdentically()
        {
            SimulationWorld w = Solar();
            SimulationWorld copy = new SimulationWorld();
            copy.Settings.MaxAdvanceMilliseconds = 0.0;
            RoundTrip(DataFor(w)).World.ApplyTo(copy);
            w.Advance(30.0 * PhysicalConstants.SecondsPerDay);
            copy.Advance(30.0 * PhysicalConstants.SecondsPerDay);
            for (int i = 0; i < w.Bodies.Count; i++) AssertSameBody(w.Bodies[i], copy.Bodies[i]);
        }

        [Test]
        public void DamagedFilesAreRejectedWithoutThrowing()
        {
            string good = SaveCodec.Encode(DataFor(Solar()));
            string flipped = good.Substring(0, good.Length / 2) + "7" + good.Substring(good.Length / 2 + 1);
            if (flipped == good) flipped = good.Substring(0, good.Length / 2) + "8" + good.Substring(good.Length / 2 + 1);
            string newer = good.Replace("COSMOS-SAVE 1 ", "COSMOS-SAVE 99 ");
            string[] bad = { null, "", "hello", "COSMOS-SAVE 1 0000000000000000\n{", good.Substring(0, good.Length - 20), flipped, newer };
            foreach (string s in bad)
            {
                DecodeResult r = SaveCodec.Decode(s);
                Assert.IsFalse(r.Ok);
                Assert.IsTrue(r.Error.Length > 0);
            }
            Assert.IsTrue(SaveCodec.Decode(newer).Error.Contains("newer"));
            // valid checksum, broken content
            string junk = "[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[";
            Assert.IsFalse(SaveCodec.Decode("COSMOS-SAVE 1 " + SaveCodec.Checksum(junk).ToString("x16") + "\n" + junk).Ok);
        }

        [Test]
        public void InvalidObjectsAreSkippedWithAWarning()
        {
            SaveData d = DataFor(Solar());
            d.World.Bodies[1].Radius = -5.0;
            d.World.Bodies[2].Position = new Vec3d(double.NaN, 0, 0);
            DecodeResult r = SaveCodec.Decode(SaveCodec.Encode(d));
            Assert.IsTrue(r.Ok, r.Error);
            Assert.AreEqual(d.World.Bodies.Count - 2, r.Data.World.Bodies.Count);
            Assert.AreEqual(2, r.Warnings.Count);
        }

        static string TempFolder() { return Path.Combine(Path.GetTempPath(), "cosmos-test-" + Guid.NewGuid().ToString("N")); }

        [Test]
        public void StoreSavesRenamesDuplicatesAndDeletes()
        {
            SaveStore store = new SaveStore(TempFolder());
            try
            {
                string error, id = store.NewId();
                Assert.IsTrue(store.Write(id, DataFor(Solar()), new byte[] { 1, 2, 3 }, out error), error);
                Assert.AreEqual(1, store.List().Count);
                Assert.IsNotNull(store.List()[0].ThumbnailPath);
                Assert.AreEqual(store.List()[0].BodyCount, Solar().Bodies.Count);
                Assert.IsTrue(store.Rename(id, "  My System  ", out error), error);
                Assert.AreEqual("My System", store.Load(id).Data.Name);
                string copy = store.Duplicate(id, out error);
                Assert.IsNotNull(copy, error);
                Assert.AreEqual("My System copy", store.Load(copy).Data.Name);
                Assert.IsNotNull(store.Inspect(copy).ThumbnailPath);
                Assert.AreEqual("My System 2", store.UniqueName("My System"));
                Assert.IsTrue(store.Delete(id, out error), error);
                Assert.AreEqual(1, store.List().Count);
                Assert.IsFalse(store.Exists(id));
                Assert.AreEqual(0, Directory.GetFiles(store.Folder, id + "*").Length);
            }
            finally { if (Directory.Exists(store.Folder)) Directory.Delete(store.Folder, true); }
        }

        [Test]
        public void ADamagedSaveFallsBackToItsBackup()
        {
            SaveStore store = new SaveStore(TempFolder());
            try
            {
                string error;
                SimulationWorld w = Solar();
                Assert.IsTrue(store.Write("slot", DataFor(w), null, out error), error);
                w.Bodies[0].Name = "Second version";
                Assert.IsTrue(store.Write("slot", DataFor(w), null, out error), error);      // creates the .bak
                string file = Path.Combine(store.Folder, "slot.cosmos");
                File.WriteAllText(file, File.ReadAllText(file).Substring(0, 100));
                SaveInfo info = store.List()[0];
                Assert.IsTrue(info.Damaged && info.Recoverable && info.CanLoad);
                DecodeResult r = store.Load("slot");
                Assert.IsTrue(r.Ok, r.Error);
                Assert.AreEqual("Sun", r.Data.World.Bodies[0].Name);
                Assert.AreEqual(1, r.Warnings.Count);
                Assert.IsTrue(store.Write("slot", r.Data, null, out error), error);        // repairs, keeps the damaged copy
                Assert.IsTrue(File.Exists(Path.Combine(store.Folder, "slot.damaged")));
                Assert.IsFalse(store.Inspect("slot").Damaged);
                File.Delete(Path.Combine(store.Folder, "slot.cosmos"));
                Assert.IsTrue(store.Load("slot").Ok, "a missing main file must use the backup");
            }
            finally { if (Directory.Exists(store.Folder)) Directory.Delete(store.Folder, true); }
        }

        [Test]
        public void SaveIdsCannotEscapeTheFolder()
        {
            SaveStore store = new SaveStore(TempFolder());
            string error;
            Assert.IsFalse(store.Write("../evil", new SaveData(), null, out error));
            Assert.IsFalse(store.Delete("..\\..\\x", out error));
            Assert.IsFalse(store.Load("a/b").Ok);
            Assert.IsFalse(Directory.Exists(store.Folder));
        }

        static HistoryEntry Capture(SimulationWorld w, string label)
        {
            return new HistoryEntry { Label = label, World = WorldSnapshot.Capture(w) };
        }

        [Test]
        public void UndoAndRedoRestoreDeletionAndEdits()
        {
            SimulationWorld w = Solar();
            UndoHistory h = new UndoHistory();
            int count = w.Bodies.Count;
            CelestialBody mars = w.Bodies.Find(b => b.Name == "Mars");
            int marsId = mars.Id;
            double marsMass = mars.Mass;
            h.Record(null, 0.0, () => Capture(w, "Change mass"));
            mars.Mass *= 10.0;
            h.Record(null, 5.0, () => Capture(w, "Delete Mars"));
            w.Remove(marsId);
            Assert.AreEqual(count - 1, w.Bodies.Count);

            h.Undo(e => Capture(w, e.Label)).World.ApplyTo(w);
            Assert.AreEqual(count, w.Bodies.Count);
            Assert.AreEqual(marsMass * 10.0, w.Get(marsId).Mass);
            h.Undo(e => Capture(w, e.Label)).World.ApplyTo(w);
            Assert.AreEqual(marsMass, w.Get(marsId).Mass);
            Assert.AreEqual(0, h.UndoCount);
            Assert.AreEqual(2, h.RedoCount);
            Assert.IsNull(h.Undo(e => Capture(w, e.Label)));

            h.Redo(e => Capture(w, e.Label)).World.ApplyTo(w);
            h.Redo(e => Capture(w, e.Label)).World.ApplyTo(w);
            Assert.IsNull(w.Get(marsId));
            Assert.AreEqual(count - 1, w.Bodies.Count);
        }

        [Test]
        public void DraggingASliderIsOneUndoStep()
        {
            SimulationWorld w = Solar();
            UndoHistory h = new UndoHistory();
            for (int i = 0; i < 30; i++) h.Record("mass:3", i * 0.1, () => Capture(w, "mass"));
            Assert.AreEqual(1, h.UndoCount);
            h.Record("mass:3", 10.0, () => Capture(w, "mass"));   // a later drag
            h.Record("radius:3", 10.1, () => Capture(w, "radius"));
            h.Break();
            h.Record("radius:3", 10.2, () => Capture(w, "radius"));
            Assert.AreEqual(4, h.UndoCount);
            h.Undo(e => Capture(w, e.Label));
            h.Record("radius:3", 10.3, () => Capture(w, "new"));
            Assert.AreEqual(0, h.RedoCount);                       // a new change discards redo
            h.Capacity = 3;
            h.Push(Capture(w, "x"));
            Assert.AreEqual(3, h.UndoCount);
        }

        [Test]
        public void UndoCanRewindACollision()
        {
            SimulationWorld w = new SimulationWorld();
            w.Settings.MaxAdvanceMilliseconds = 0.0;
            CelestialBody planet = BodyFactory.CreatePlanet("P", PlanetClass.Rocky, 1.0);
            CelestialBody rock = BodyFactory.CreateAsteroid("A", 1.57e15);
            rock.Position = new Vec3d(1.2e8, 4e6, 0);
            rock.Velocity = new Vec3d(-2e4, 0, 0);
            w.Add(planet);
            w.Add(rock);
            UndoHistory h = new UndoHistory();
            w.CollisionImminent += () => h.Push(Capture(w, "Collision"));
            for (int i = 0; i < 200 && w.Bodies.Count == 2; i++) w.Advance(100.0);
            Assert.AreEqual(1, w.Bodies.Count);
            Assert.AreEqual(1, h.UndoCount);
            h.Undo(e => Capture(w, e.Label)).World.ApplyTo(w);
            Assert.AreEqual(2, w.Bodies.Count);
            double gap = (w.Bodies[0].Position - w.Bodies[1].Position).Magnitude;
            Assert.Greater(gap, w.Bodies[0].Radius + w.Bodies[1].Radius);
            Assert.AreEqual(1.57e15, w.Get(rock.Id).Mass);
        }

        [Test]
        public void RestoringKeepsIdsAndRaisesEvents()
        {
            SimulationWorld w = Solar();
            WorldSnapshot s = WorldSnapshot.Capture(w);
            int removedId = w.Bodies[2].Id;
            w.Remove(removedId);
            CelestialBody extra = w.Add(BodyFactory.CreatePlanet("Extra", PlanetClass.Rocky, 1.0));
            List<int> added = new List<int>(), removed = new List<int>();
            w.BodyAdded += b => added.Add(b.Id);
            w.BodyRemoved += b => removed.Add(b.Id);
            w.Settings.MaxBodies = 3;                                // restoring must ignore the limit
            s.ApplyTo(w);
            Assert.AreEqual(s.Bodies.Count, w.Bodies.Count);
            Assert.AreEqual(1, added.Count);
            Assert.AreEqual(removedId, added[0]);
            Assert.AreEqual(1, removed.Count);
            Assert.AreEqual(extra.Id, removed[0]);
            Assert.Greater(w.NextId, extra.Id);                      // ids are never reused
        }
    }
}
