using System;
using System.Collections.Generic;
using System.IO;
using Cosmos.Simulation;
using Cosmos.Simulation.Persistence;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cosmos.Runtime
{
    /// <summary>The playable simulation: world, rendering and interaction. The HUD talks to this class.</summary>
    public sealed class Session : IDisposable
    {
        public static readonly double[] Speeds = { 0.1, 0.5, 1, 2, 5, 10, 100, 1e3, 1e4, 1e5, 1e6, 1e7 };

        public readonly CosmosApp App;
        public readonly SimulationWorld World;
        public readonly BodyViews Views;
        public readonly OrbitRenderer Orbits;
        public readonly PresetInfo Preset;
        public ViewFrame Frame { get; private set; }
        public bool Paused;
        public double Speed = 1e5;
        public int SelectedId { get; private set; }
        public CelestialBody Selected { get { return SelectedId >= 0 ? World.Get(SelectedId) : null; } }
        public SpaceCamera Cam { get { return App.SpaceCam; } }
        public event Action SelectionChanged;
        public event Action<string> Toasted;
        /// <summary>Raised after undo/redo replaced the world's state.</summary>
        public event Action WorldRestored;

        public readonly UndoHistory History = new UndoHistory();
        /// <summary>Save slot that "Save" overwrites (null until saved or loaded).</summary>
        public string SaveId;
        /// <summary>Set when this session was opened from a save; "Restart" returns to that state.</summary>
        public SaveData Baseline;
        /// <summary>Simulation held by an open menu (the player's own pause state is kept separately).</summary>
        public bool Held;
        public int Revision { get; private set; }
        public CinematicMode Cinematic { get; private set; }
        int autosavedRevision;
        double autosavedSimTime;
        public bool HasAutosaved { get; private set; }
        List<int> moveGroup;

        double lastStep;
        bool dirty = true;
        float syncTimer;

        // pointer gesture state
        Vector2 pressPos, lastPointer, pinchMid;
        bool pressed, dragging, secondary, pinching;
        float pinchDistance, pinchAngle, lastClickTime;
        int lastClickId = -1;

        // tap-to-place state
        CelestialBody placeBody, placeParent;
        double placeE, placeInc;
        public bool Placing { get { return placeBody != null; } }
        public CelestialBody PlacementParent { get { return placeParent; } }

        sealed class Flash { public int BodyId; public Vec3d Position; public double Radius; public float Age; public Transform T; public Material M; }
        readonly List<Flash> flashes = new List<Flash>();
        readonly Mesh flashMesh;
        readonly Texture2D flashTexture;

        public Session(CosmosApp app, SimulationWorld world, PresetInfo preset)
        {
            App = app;
            World = world;
            Preset = preset;
            SelectedId = -1;
            ApplySimulationSettings();
            Views = new BodyViews(app.Textures, app.Quality);
            Orbits = new OrbitRenderer();
            flashMesh = Meshes.Quad();
            flashTexture = TextureService.Upload(Cosmos.Procedural.EffectTextures.Glow(128), 128, 128, true, true, TextureWrapMode.Clamp, TextureWrapMode.Clamp);
            World.Warning += Toast;
            World.CollisionImminent += OnCollisionImminent;
            World.CollisionOccurred += OnCollision;
            World.BodyAdded += OnStructureChanged;
            World.BodyRemoved += OnStructureChanged;
            Views.Sync(World);
            FrameStart();
        }

        public void ApplySimulationSettings()
        {
            UserSettings s = UserSettings.Current;
            World.Settings.Apply((PhysicsQuality)s.physicsAccuracy);
            World.Settings.EnableCollisions = s.collisions;
            World.Settings.MaxBodies = s.maxBodies;
            World.Settings.MaxAdvanceMilliseconds = App.Quality.PhysicsMilliseconds;
        }

        // ------------------------------------------------------------------ framing and camera

        CelestialBody Find(string name)
        {
            for (int i = 0; i < World.Bodies.Count; i++) if (World.Bodies[i].Name == name) return World.Bodies[i];
            return null;
        }

        CelestialBody BrightestStar()
        {
            CelestialBody best = null;
            for (int i = 0; i < World.Bodies.Count; i++)
                if (World.Bodies[i].Luminosity > 0.0 && (best == null || World.Bodies[i].Luminosity > best.Luminosity)) best = World.Bodies[i];
            return best;
        }

        void Extent(out Vec3d centre, out double distance)
        {
            centre = World.CenterOfMass();
            double max = 0.0;
            for (int i = 0; i < World.Bodies.Count; i++) max = Math.Max(max, (World.Bodies[i].Position - centre).Magnitude);
            distance = Math.Max(max * 2.4, 1e8);
        }

        void FrameStart()
        {
            Cam.AimYawDegrees = 0f;
            Cam.AimPitchDegrees = 0f;
            Cam.SnapAngles(-1.2f, 0.62f);
            CelestialBody focus = Preset != null && Preset.FocusName.Length > 0 ? Find(Preset.FocusName) : null;
            if (focus != null)
            {
                Cam.JumpFollow(focus, Preset.ViewDistance > 0.0 ? Preset.ViewDistance : focus.Radius * 6.0);
                CelestialBody star = BrightestStar();
                if (star != null && star != focus)
                {
                    Vector3 dir = ViewFrame.Axis((star.Position - focus.Position).Normalized);
                    Cam.SnapAngles(Mathf.Atan2(dir.z, dir.x) + 0.95f, focus.Kind == BodyKind.BlackHole ? 0.1f : 0.30f);   // lit side / near the disk plane
                }
            }
            else if (World.Bodies.Count > 0)
            {
                Vec3d c; double d;
                Extent(out c, out d);
                Cam.Jump(c, Preset != null && Preset.ViewDistance > 0.0 ? Preset.ViewDistance : d);
            }
            else Cam.Jump(Vec3d.Zero, 3.0 * PhysicalConstants.AU);
        }

        public void FocusSelected()
        {
            CelestialBody b = Selected;
            if (b == null) { Toast("Select an object first."); return; }
            Cam.Follow(b, Math.Max(b.Radius * (b.Kind == BodyKind.BlackHole ? 40.0 : (b.IsStar ? 5.0 : 4.2)), 1e3));
        }

        public void FrameAll()
        {
            if (World.Bodies.Count == 0) { Cam.FlyTo(Vec3d.Zero, 3.0 * PhysicalConstants.AU); return; }
            Vec3d c; double d;
            Extent(out c, out d);
            Cam.FlyTo(c, d);
        }

        public void TopView() { Cam.SetAngles(Cam.TargetYaw, 1.55f); }
        public void SideView() { Cam.SetAngles(Cam.TargetYaw, 0.03f); }
        public void ResetView() { Cam.SetAngles(-1.2f, 0.62f); FrameAll(); }

        // ------------------------------------------------------------------ time

        public void TogglePause() { Paused = !Paused; }

        public void StepSpeed(int direction)
        {
            int i = 0;
            while (i < Speeds.Length - 1 && Speeds[i] < Speed * 0.999) i++;
            if (direction < 0 && Speeds[i] > Speed * 1.001 && i > 0) i--;      // custom speed between two presets
            else if (!(direction > 0 && Speeds[i] > Speed * 1.001)) i += direction;
            SetSpeed(Speeds[Mathf.Clamp(i, 0, Speeds.Length - 1)]);
        }

        public void SetSpeed(double s)
        {
            double value = Math.Max(0.01, Math.Min(1e8, s));
            if (value == Speed) return;
            RecordSettings("Change time speed", "speed");
            Speed = value;
        }

        // ------------------------------------------------------------------ selection and editing

        public void Select(int id)
        {
            if (id >= 0 && World.Get(id) == null) id = -1;
            bool changed = id != SelectedId;
            SelectedId = id;
            if ((changed || id >= 0) && SelectionChanged != null) SelectionChanged();
        }

        public void CycleSelection(int direction)
        {
            if (World.Bodies.Count == 0) return;
            List<CelestialBody> sorted = new List<CelestialBody>(World.Bodies);
            sorted.Sort((a, b) => b.Mass.CompareTo(a.Mass));
            int i = sorted.FindIndex(x => x.Id == SelectedId);
            i = i < 0 ? 0 : (i + direction + sorted.Count) % sorted.Count;
            Select(sorted[i].Id);
            FocusSelected();
        }

        public void MarkDirty() { dirty = true; Orbits.Invalidate(); }
        void OnStructureChanged(CelestialBody b) { dirty = true; }

        public CelestialBody ParentOf(CelestialBody b)
        {
            int[] par = Orbits.Parents(World);
            int i = World.Bodies.IndexOf(b);
            return i >= 0 && i < par.Length && par[i] >= 0 && par[i] < World.Bodies.Count ? World.Bodies[par[i]] : null;
        }

        public string UniqueName(string name)
        {
            if (Find(name) == null) return name;
            for (int n = 2; n < 1000; n++) if (Find(name + " " + n) == null) return name + " " + n;
            return name;
        }

        public CelestialBody Add(CelestialBody body)
        {
            body.Name = UniqueName(body.Name);
            HistoryEntry before = WorldEntry("Add " + body.Name);
            CelestialBody added = World.Add(body);
            if (added == null) return null;
            History.Push(before);
            Revision++;
            Views.Sync(World);
            Orbits.Invalidate();
            Select(added.Id);
            Toast("Added " + added.Name);
            if (World.Bodies.Count == 1) FocusSelected();
            return added;
        }

        public void Delete(int id)
        {
            CelestialBody b = World.Get(id);
            if (b == null) return;
            string name = b.Name;
            Record("Delete " + name);
            World.Remove(id);
            if (SelectedId == id) Select(-1);
            Toast("Removed " + name);
        }

        public void DuplicateSelected()
        {
            CelestialBody b = Selected;
            if (b == null) { Toast("Select an object to duplicate."); return; }
            CelestialBody copy = b.Clone();
            copy.Name = b.Name + " copy";
            CelestialBody parent = ParentOf(b);
            OrbitalElements el = new OrbitalElements();
            if (parent != null)
                el = OrbitalMechanics.FromState(b.Position - parent.Position, b.Velocity - parent.Velocity, PhysicalConstants.G * (parent.Mass + b.Mass));
            if (parent != null && el.IsBound)
            {
                double mean = OrbitalMechanics.TrueToMean(el.TrueAnomaly, el.Eccentricity) + Math.PI * 0.5;   // a quarter orbit ahead
                double nu = OrbitalMechanics.MeanToTrue(mean, el.Eccentricity);
                Vec3d r, v;
                OrbitalMechanics.ToState(el.SemiMajorAxis, el.Eccentricity, el.Inclination, el.LongitudeOfAscendingNode, el.ArgumentOfPeriapsis, nu, el.Mu, out r, out v);
                copy.Position = parent.Position + r;
                copy.Velocity = parent.Velocity + v;
                copy.ParentHintId = parent.Id;
            }
            else
            {
                double gap = Math.Max(b.Radius * 6.0, b.IsStar ? 0.3 * PhysicalConstants.AU : 1e6);
                copy.Position = b.Position + new Vec3d(gap, 0.0, 0.0);
                Toast("No closed orbit to copy: placed beside it (gravity will pull them together).");
            }
            Add(copy);
        }

        public void Circularize() { SetOrbitSpeed(1.0, true, null, "Circularize "); }

        /// <summary>Sets the speed relative to the parent to factor × circular speed (optionally forcing a tangential direction).</summary>
        public void SetOrbitSpeed(double factor, bool tangential) { SetOrbitSpeed(factor, tangential, "orbit:" + SelectedId, "Change orbit of "); }

        void SetOrbitSpeed(double factor, bool tangential, string key, string label)
        {
            CelestialBody b = Selected;
            CelestialBody p = b == null ? null : ParentOf(b);
            if (p == null) { Toast("This object is not orbiting anything."); return; }
            Vec3d r = b.Position - p.Position, v = b.Velocity - p.Velocity;
            Vec3d h = Vec3d.Cross(r, v);
            if (h.SqrMagnitude <= 0.0) h = new Vec3d(0, 0, 1);
            Vec3d direction = tangential || v.SqrMagnitude <= 0.0 ? Vec3d.Cross(h.Normalized, r.Normalized).Normalized : v.Normalized;
            double circular = OrbitalMechanics.CircularSpeed(PhysicalConstants.G * (p.Mass + b.Mass), r.Magnitude);
            Record(label + b.Name, key);
            b.Velocity = p.Velocity + direction * (factor * circular);
            MarkDirty();
        }

        public void ReverseOrbit()
        {
            CelestialBody b = Selected;
            if (b == null) return;
            CelestialBody p = ParentOf(b);
            Record("Reverse " + b.Name);
            Vec3d frame = p != null ? p.Velocity : Vec3d.Zero;
            b.Velocity = frame - (b.Velocity - frame);
            MarkDirty();
        }

        public void StopBody()
        {
            CelestialBody b = Selected;
            if (b == null) return;
            CelestialBody p = ParentOf(b);
            Record("Stop " + b.Name);
            b.Velocity = p != null ? p.Velocity : Vec3d.Zero;
            MarkDirty();
            Toast(p != null ? b.Name + " stopped relative to " + p.Name + ": it will fall." : b.Name + " stopped.");
        }

        /// <summary>Moves the selected body nearer to or further from what it orbits, keeping the orbit's shape
        /// (speed scales by sqrt(old/new), as Kepler requires). Its moons move with it.</summary>
        public void SetOrbitDistance(double metres)
        {
            CelestialBody b = Selected;
            CelestialBody p = b == null ? null : ParentOf(b);
            if (p == null) { Toast("This object is not orbiting anything."); return; }
            Vec3d r = b.Position - p.Position, v = b.Velocity - p.Velocity;
            double old = r.Magnitude;
            if (!(old > 0.0) || !(metres > 0.0) || double.IsInfinity(metres)) return;
            metres = Math.Max(metres, SpawnPlanner.MinimumDistance(b, p));
            // Work out which moons travel with it once per gesture, before anything has moved.
            bool fresh = Record("Move " + b.Name, "distance:" + b.Id);
            if (fresh || moveGroup == null || !moveGroup.Contains(b.Id)) moveGroup = Family(b);
            Vec3d dp = p.Position + r * (metres / old) - b.Position;
            Vec3d dv = p.Velocity + v * Math.Sqrt(old / metres) - b.Velocity;
            for (int i = 0; i < moveGroup.Count; i++)
            {
                CelestialBody m = World.Get(moveGroup[i]);
                if (m == null) continue;
                m.Position += dp;
                m.Velocity += dv;
            }
            MarkDirty();
        }

        List<int> Family(CelestialBody root)
        {
            int[] parents = OrbitalMechanics.ResolveParents(World.Bodies);
            int index = World.Bodies.IndexOf(root);
            List<int> ids = new List<int>();
            for (int i = 0; i < World.Bodies.Count; i++)
            {
                int j = i, guard = 0;
                while (j >= 0 && j != index && guard++ < World.Bodies.Count) j = parents[j];
                if (j == index) ids.Add(World.Bodies[i].Id);
            }
            return ids;
        }

        public void Restart()
        {
            if (Baseline != null) { App.Open(Baseline, SaveId); return; }
            if (Preset != null) App.StartPreset(Preset);
            else App.StartEmpty();
        }

        // ------------------------------------------------------------------ undo / redo

        HistoryEntry WorldEntry(string label)
        {
            return new HistoryEntry { Label = label, World = WorldSnapshot.Capture(World), SelectedId = SelectedId };
        }

        HistoryEntry SettingsEntry(string label)
        {
            UserSettings u = UserSettings.Current;
            SettingsState state = new SettingsState { Speed = Speed, PhysicsAccuracy = u.physicsAccuracy, Collisions = u.collisions };
            return new HistoryEntry { Label = label, Settings = state, SelectedId = SelectedId };
        }

        /// <summary>Call BEFORE changing the world. Repeated calls with the same key (slider drags) merge into one step.</summary>
        public bool Record(string label, string key = null)
        {
            Revision++;
            return History.Record(key, Time.unscaledTime, () => WorldEntry(label));
        }

        public void RecordSettings(string label, string key = null)
        {
            Revision++;
            History.Record(key, Time.unscaledTime, () => SettingsEntry(label));
        }

        public void Undo() { ApplyHistory(History.Undo(CaptureLike), "Undo", "Nothing to undo."); }
        public void Redo() { ApplyHistory(History.Redo(CaptureLike), "Redo", "Nothing to redo."); }

        HistoryEntry CaptureLike(HistoryEntry like) { return like.World != null ? WorldEntry(like.Label) : SettingsEntry(like.Label); }

        void ApplyHistory(HistoryEntry e, string verb, string nothing)
        {
            if (e == null) { Toast(nothing); return; }
            Revision++;
            moveGroup = null;
            if (e.World != null)
            {
                CancelPlacement();
                ClearFlashes();
                e.World.ApplyTo(World);
                Paused = true;           // so the restored moment can be looked at (a collision would repeat at once)
                Views.Sync(World);
                Orbits.Invalidate();
                int target = World.Get(e.SelectedId) != null ? e.SelectedId : -1;
                if (target != SelectedId) Select(target);
                if (WorldRestored != null) WorldRestored();
                Toast(verb + ": " + e.Label + " (paused)");
                return;
            }
            SettingsState s = e.Settings;
            Speed = s.Speed;
            UserSettings u = UserSettings.Current;
            u.physicsAccuracy = s.PhysicsAccuracy;
            u.collisions = s.Collisions;
            u.Save();
            ApplySimulationSettings();
            if (WorldRestored != null) WorldRestored();
            Toast(verb + ": " + e.Label);
        }

        void OnCollisionImminent()
        {
            History.Push(WorldEntry("Collision"));
            Revision++;
        }

        // ------------------------------------------------------------------ saving

        public SaveData ToSaveData(string name)
        {
            UserSettings u = UserSettings.Current;
            // While filming, save the player's own camera and speed, not the current shot's.
            CameraState view = Cinematic != null ? Cinematic.Before : new CameraState
            {
                Focus = Cam.Focus, Distance = Cam.TargetDistance, Yaw = Cam.TargetYaw, Pitch = Cam.TargetPitch, FollowId = Cam.FollowId
            };
            return new SaveData
            {
                Name = name, PresetId = Preset != null ? Preset.Id : "", World = WorldSnapshot.Capture(World),
                Speed = Cinematic != null ? Cinematic.SpeedBefore : Speed, Paused = Paused,
                PhysicsAccuracy = u.physicsAccuracy, Collisions = u.collisions, MaxBodies = u.maxBodies,
                SelectedId = SelectedId, FollowId = view.FollowId, CameraFocus = view.Focus, CameraDistance = view.Distance,
                CameraYaw = view.Yaw, CameraPitch = view.Pitch
            };
        }

        public void RestoreView(SaveData d)
        {
            Speed = d.Speed;
            Paused = d.Paused;
            Cam.Restore(d.CameraFocus, d.CameraDistance, d.CameraYaw, d.CameraPitch, World.Get(d.FollowId) != null ? d.FollowId : -1);
            if (World.Get(d.SelectedId) != null) Select(d.SelectedId);
        }

        public bool NeedsAutosave
        {
            get { return World.Bodies.Count > 0 && (Revision != autosavedRevision || (Baseline != null && World.SimTime != autosavedSimTime)); }
        }

        public void MarkAutosaved() { autosavedRevision = Revision; autosavedSimTime = World.SimTime; HasAutosaved = true; }

        // ------------------------------------------------------------------ cinematic

        public void ToggleCinematic()
        {
            if (Cinematic != null)
            {
                Cinematic.Dispose();
                Cinematic = null;
                if (App.Hud != null) App.Hud.SetVisible(true);
                return;
            }
            if (World.Bodies.Count == 0) { Toast("Add something to film first."); return; }
            CancelPlacement();
            if (App.Hud != null) App.Hud.SetVisible(false);
            Cinematic = new CinematicMode(this);
        }

        public void Screenshot()
        {
            string file = "cosmos_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
            string full = Path.Combine(Application.persistentDataPath, file);
            ScreenCapture.CaptureScreenshot(Application.isMobilePlatform ? file : full);
            Toast("Screenshot saved to " + full);
        }

        public void Toast(string message) { if (Toasted != null) Toasted(message); }

        // ------------------------------------------------------------------ tap-to-place

        public void BeginPlacement(CelestialBody body, CelestialBody parent, double eccentricity, double inclination)
        {
            placeBody = body;
            placeParent = parent;
            placeE = eccentricity;
            placeInc = inclination;
        }

        public void CancelPlacement() { placeBody = null; placeParent = null; }

        bool PlanePoint(Vector2 screen, CelestialBody parent, out Vec3d point)
        {
            point = Vec3d.Zero;
            Ray ray = Cam.Camera.ScreenPointToRay(screen);
            Plane plane = new Plane(Vector3.up, Frame.Point(parent.Position));
            float enter;
            if (!plane.Raycast(ray, out enter)) return false;
            point = Frame.ToSim(ray.GetPoint(enter));
            return true;
        }

        public string PlacementReadout(Vector2 screen)
        {
            Vec3d point;
            if (!Placing || !PlanePoint(screen, placeParent, out point)) return "";
            Vec3d rel = point - placeParent.Position;
            return Format.Distance(Math.Sqrt(rel.x * rel.x + rel.y * rel.y)) + " from " + placeParent.Name;
        }

        void PlaceAt(Vector2 screen)
        {
            Vec3d point;
            if (World.Get(placeParent.Id) == null) { CancelPlacement(); return; }
            if (!PlanePoint(screen, placeParent, out point)) { Toast("Tilt the camera so you see the orbital plane, then tap."); return; }
            SpawnOrbit o = SpawnPlanner.OrbitThroughPoint(placeParent, point, placeE, placeInc);
            if (o.Distance < SpawnPlanner.MinimumDistance(placeBody, placeParent)) { Toast("Too close to " + placeParent.Name + "."); return; }
            CelestialBody body = placeBody;
            SpawnPlanner.PlaceInOrbit(body, placeParent, o);
            CancelPlacement();
            Add(body);
        }

        // ------------------------------------------------------------------ collisions

        void OnCollision(CollisionEvent e)
        {
            CelestialBody survivor = World.Get(e.SurvivorId);
            if (Cam.FollowId == e.AbsorbedId && survivor != null) Cam.Follow(survivor, Cam.Distance);
            if (SelectedId == e.AbsorbedId) Select(e.SurvivorId);
            Toast(e.SurvivorName + " absorbed " + e.AbsorbedName + " · impact energy " + Format.Energy(e.ImpactEnergy));

            Flash f = new Flash { BodyId = e.SurvivorId, Position = e.Position, Radius = survivor != null ? survivor.Radius : 1e6 };
            GameObject go = new GameObject("Impact flash");
            go.AddComponent<MeshFilter>().sharedMesh = flashMesh;
            f.M = Materials.Create("CosmosGlow");
            f.M.SetTexture("_MainTex", flashTexture);
            f.M.SetFloat("_ZTest", 8f);
            go.AddComponent<MeshRenderer>().sharedMaterial = f.M;
            f.T = go.transform;
            flashes.Add(f);
        }

        void ClearFlashes()
        {
            for (int i = 0; i < flashes.Count; i++) { Object.Destroy(flashes[i].T.gameObject); Object.Destroy(flashes[i].M); }
            flashes.Clear();
        }

        void UpdateFlashes(float dt)
        {
            for (int i = flashes.Count - 1; i >= 0; i--)
            {
                Flash f = flashes[i];
                f.Age += dt;
                if (f.Age > 3f) { Object.Destroy(f.T.gameObject); Object.Destroy(f.M); flashes.RemoveAt(i); continue; }
                CelestialBody b = World.Get(f.BodyId);
                if (b != null) f.Position = b.Position;
                float radius;
                Vector3 p = Frame.Place(f.Position, f.Radius, out radius);
                float px = Frame.PixelSize(Mathf.Max(Frame.Depth(p), 0.01f));
                float size = Mathf.Max(radius * (3f + f.Age * 5f), px * (40f + f.Age * 60f));
                f.T.position = p;
                f.T.rotation = Cam.Camera.transform.rotation;
                f.T.localScale = Vector3.one * size;
                float fade = Mathf.Clamp01(1f - f.Age / 3f);
                f.M.SetColor("_Color", new Color(1f, 0.55f + 0.4f * fade, 0.25f + 0.6f * fade * fade, fade * 1.6f));
            }
        }

        // ------------------------------------------------------------------ frame

        public void Update(float dt)
        {
            HandleInput(dt);
            if (Cinematic != null) Cinematic.Update(dt);
            lastStep = 0.0;
            if (!Paused && !Held && World.Bodies.Count > 0) lastStep = World.Advance(dt * Speed);
            syncTimer += dt;
            if (dirty || syncTimer > 0.25f)
            {
                Views.Sync(World);
                syncTimer = 0f;
                dirty = false;
            }
        }

        public void LateUpdate(float dt)
        {
            Frame = Cam.Tick(World, dt);
            UserSettings s = UserSettings.Current;
            Views.Update(World, Frame, Cam.Camera, lastStep, dt, s.showAtmospheres || Cinematic != null, s.brightMode && Cinematic == null);
            Orbits.Rebuild(World, Frame, SelectedId, App.Quality.OrbitSamples, s.showOrbits && Cinematic == null);
            App.Sky.Follow(Frame.CameraPosition);
            UpdateFlashes(dt);
        }

        void HandleInput(float dt)
        {
            IInputBackend input = CosmosInput.Current;
            Hud hud = App.Hud;
            if (hud == null) return;
            if (App.Library != null)
            {
                pressed = false;
                if (input.KeyDown(CosmosKey.Escape)) App.CloseLibrary();
                return;
            }
            if (Cinematic != null)
            {
                pressed = false;
                if (input.KeyDown(CosmosKey.Escape) || input.KeyDown(CosmosKey.C) || (Cinematic.Age > 0.5f && input.PrimaryUp)) ToggleCinematic();   // on release, so the tap can't also press the HUD
                else if (input.KeyDown(CosmosKey.Space)) TogglePause();
                return;
            }
            if (!hud.IsTyping) Shortcuts(input, hud, dt);
            if (!hud.MenuOpen) Pointer(input, hud);
        }

        void Shortcuts(IInputBackend input, Hud hud, float dt)
        {
            if (input.KeyDown(CosmosKey.Escape))
            {
                if (Placing) CancelPlacement();
                else hud.TogglePauseMenu();
            }
            if (hud.MenuOpen) return;
            if (input.KeyHeld(CosmosKey.Control))
            {
                if (input.KeyDown(CosmosKey.Z)) { if (input.KeyHeld(CosmosKey.Shift)) Redo(); else Undo(); }
                if (input.KeyDown(CosmosKey.Y)) Redo();
                if (input.KeyDown(CosmosKey.S)) App.QuickSave();
                if (input.KeyDown(CosmosKey.O)) App.OpenLibrary();
                return;   // Ctrl combinations never fly the camera or toggle layers
            }
            if (input.KeyDown(CosmosKey.C)) ToggleCinematic();
            if (input.KeyDown(CosmosKey.Space)) TogglePause();
            if (input.KeyDown(CosmosKey.Plus)) StepSpeed(1);
            if (input.KeyDown(CosmosKey.Minus)) StepSpeed(-1);
            if (input.KeyDown(CosmosKey.Delete) && Selected != null) Delete(SelectedId);
            if (input.KeyDown(CosmosKey.F)) FocusSelected();
            if (input.KeyDown(CosmosKey.Home)) ResetView();
            if (input.KeyDown(CosmosKey.Tab) || input.KeyDown(CosmosKey.M)) FrameAll();
            if (input.KeyDown(CosmosKey.Q)) CycleSelection(-1);
            if (input.KeyDown(CosmosKey.E)) CycleSelection(1);
            if (input.KeyDown(CosmosKey.O)) { UserSettings.Current.showOrbits = !UserSettings.Current.showOrbits; UserSettings.Current.Save(); }
            if (input.KeyDown(CosmosKey.L)) { UserSettings.Current.showLabels = !UserSettings.Current.showLabels; UserSettings.Current.Save(); }
            if (input.KeyDown(CosmosKey.F12)) Screenshot();

            float x = (input.KeyHeld(CosmosKey.D) ? 1f : 0f) - (input.KeyHeld(CosmosKey.A) ? 1f : 0f);
            float z = (input.KeyHeld(CosmosKey.W) ? 1f : 0f) - (input.KeyHeld(CosmosKey.S) ? 1f : 0f);
            Cam.Move(new Vector3(x, 0f, z), dt);
        }

        void Pointer(IInputBackend input, Hud hud)
        {
            float sensitivity = UserSettings.Current.cameraSensitivity;
            Vector2 p = input.PointerPosition;
            bool overUi = hud.IsOverUi(p);

            if (input.TouchCount >= 2)
            {
                Vector2 a = input.Touch(0), b = input.Touch(1);
                float dist = Vector2.Distance(a, b);
                Vector2 mid = (a + b) * 0.5f;
                float angle = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
                if (pinching && pinchDistance > 1f && !hud.IsOverUi(mid))
                {
                    Cam.Zoom(pinchDistance / Mathf.Max(dist, 1f));
                    Cam.TargetYaw -= Mathf.DeltaAngle(pinchAngle, angle) * Mathf.Deg2Rad;
                    Cam.Pan(mid - pinchMid);
                }
                pinching = true;
                pinchDistance = dist;
                pinchMid = mid;
                pinchAngle = angle;
                pressed = false;
                return;
            }
            pinching = false;

            if (input.PrimaryDown)
            {
                pressed = !overUi;
                dragging = false;
                pressPos = p;
                lastPointer = p;
            }
            if (input.SecondaryDown)
            {
                secondary = !overUi;
                lastPointer = p;
            }
            Vector2 delta = p - lastPointer;
            float threshold = Mathf.Max(8f, Screen.dpi * 0.05f);
            if (pressed && input.PrimaryHeld)
            {
                if (!dragging && (p - pressPos).magnitude > threshold) dragging = true;
                if (dragging)
                {
                    if (input.KeyHeld(CosmosKey.Shift)) Cam.Pan(delta);
                    else Cam.Rotate(delta, sensitivity);
                }
            }
            else if (secondary && input.SecondaryHeld) Cam.Rotate(delta, sensitivity);
            else if (input.MiddleHeld && !overUi) Cam.Pan(delta);
            lastPointer = p;

            if (input.PrimaryUp)
            {
                if (pressed && !dragging && !overUi) Click(p);
                pressed = false;
                dragging = false;
            }

            float scroll = input.ScrollNotches;
            if (Mathf.Abs(scroll) > 0.01f && !overUi) Cam.Zoom(Math.Pow(0.85, scroll));
        }

        void Click(Vector2 p)
        {
            if (Placing) { PlaceAt(p); return; }
            float slop = Mathf.Max(22f, Screen.dpi * 0.12f);
            int id = Views.Pick(p, slop);
            if (id < 0) { Select(-1); return; }
            bool doubleClick = id == lastClickId && Time.unscaledTime - lastClickTime < 0.35f;
            lastClickId = id;
            lastClickTime = Time.unscaledTime;
            Select(id);
            if (doubleClick) FocusSelected();
        }

        public void Dispose()
        {
            if (Cinematic != null) { Cinematic.Dispose(); Cinematic = null; }
            World.Warning -= Toast;
            World.CollisionImminent -= OnCollisionImminent;
            World.CollisionOccurred -= OnCollision;
            World.BodyAdded -= OnStructureChanged;
            World.BodyRemoved -= OnStructureChanged;
            ClearFlashes();
            Object.Destroy(flashMesh);
            Object.Destroy(flashTexture);
            Views.Dispose();
            Orbits.Dispose();
        }
    }
}
