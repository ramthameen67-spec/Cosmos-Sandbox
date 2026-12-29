using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Cosmos.Simulation.Persistence
{
    /// <summary>Everything stored in one save: the full world plus simulation settings and the camera.</summary>
    public sealed class SaveData
    {
        public string Name = "Simulation";
        public string PresetId = "";
        public DateTime CreatedUtc = DateTime.UtcNow;
        public DateTime ModifiedUtc = DateTime.UtcNow;
        public WorldSnapshot World = new WorldSnapshot();

        public double Speed = 1e5;
        public bool Paused;
        public int PhysicsAccuracy = (int)PhysicsQuality.Balanced;
        public bool Collisions = true;
        public int MaxBodies = 200;

        public int SelectedId = -1;
        public int FollowId = -1;
        public Vec3d CameraFocus;
        public double CameraDistance = 5e11;
        public float CameraYaw = -1.2f;
        public float CameraPitch = 0.45f;
    }

    public sealed class DecodeResult
    {
        public SaveData Data;            // null when the file cannot be used
        public string Error = "";
        public readonly List<string> Warnings = new List<string>();
        public bool Ok { get { return Data != null; } }
    }

    /// <summary>
    /// Versioned save format: a header line "COSMOS-SAVE &lt;version&gt; &lt;FNV-1a of the body&gt;" followed by JSON.
    /// The checksum catches truncated or edited files; values are still validated individually after it passes.
    /// </summary>
    public static class SaveCodec
    {
        public const string Magic = "COSMOS-SAVE";
        public const int Version = 1;
        public const int MaxBodiesInFile = 5000;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static ulong Checksum(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < bytes.Length; i++) { h ^= bytes[i]; h = unchecked(h * 1099511628211UL); }
            return h;
        }

        // ------------------------------------------------------------------ encode

        public static string Encode(SaveData d)
        {
            List<object> bodies = new List<object>(d.World.Bodies.Count);
            for (int i = 0; i < d.World.Bodies.Count; i++) bodies.Add(EncodeBody(d.World.Bodies[i]));

            Dictionary<string, object> root = new Dictionary<string, object>
            {
                { "name", d.Name },
                { "preset", d.PresetId ?? "" },
                { "created", d.CreatedUtc.ToString("o", Inv) },
                { "modified", d.ModifiedUtc.ToString("o", Inv) },
                { "world", new Dictionary<string, object>
                    {
                        { "name", d.World.Name }, { "simTime", d.World.SimTime }, { "nextId", d.World.NextId }, { "bodies", bodies }
                    } },
                { "settings", new Dictionary<string, object>
                    {
                        { "speed", d.Speed }, { "paused", d.Paused }, { "accuracy", d.PhysicsAccuracy },
                        { "collisions", d.Collisions }, { "maxBodies", d.MaxBodies }
                    } },
                { "view", new Dictionary<string, object>
                    {
                        { "selected", d.SelectedId }, { "follow", d.FollowId }, { "focus", Vec(d.CameraFocus) },
                        { "distance", d.CameraDistance }, { "yaw", d.CameraYaw }, { "pitch", d.CameraPitch }
                    } },
                // Derived, for reference only: positions and velocities above are what gets loaded.
                { "orbits", Orbits(d.World.Bodies) },
            };
            string json = Json.Write(root);
            return Magic + " " + Version.ToString(Inv) + " " + Checksum(json).ToString("x16", Inv) + "\n" + json;
        }

        static List<object> Vec(Vec3d v) { return new List<object> { v.x, v.y, v.z }; }

        static Dictionary<string, object> EncodeBody(CelestialBody b)
        {
            return new Dictionary<string, object>
            {
                { "id", b.Id }, { "name", b.Name }, { "kind", (int)b.Kind }, { "class", (int)b.Class }, { "stage", (int)b.Stage },
                { "mass", b.Mass }, { "radius", b.Radius }, { "pos", Vec(b.Position) }, { "vel", Vec(b.Velocity) },
                { "rotationPeriod", b.RotationPeriod }, { "tilt", b.AxialTiltDegrees }, { "spinPhase", b.SpinPhase },
                { "albedo", b.Albedo }, { "temperature", b.Temperature }, { "luminosity", b.Luminosity }, { "age", b.AgeYears },
                { "seed", b.AppearanceSeed }, { "variant", b.AppearanceVariant }, { "atmosphereGlow", b.AtmosphereGlow },
                { "atmosphereColor", new List<object> { b.AtmosphereColor.r, b.AtmosphereColor.g, b.AtmosphereColor.b } },
                { "cloudCover", b.CloudCover }, { "cloudOpacity", b.CloudOpacity }, { "nightLights", b.NightLights },
                { "ringInner", b.RingInner }, { "ringOuter", b.RingOuter }, { "ringOpacity", b.RingOpacity },
                { "texture", b.TextureKey ?? "" }, { "parentHint", b.ParentHintId }
            };
        }

        static List<object> Orbits(List<CelestialBody> bodies)
        {
            List<object> list = new List<object>();
            int[] parents = OrbitalMechanics.ResolveParents(bodies);
            for (int i = 0; i < bodies.Count; i++)
            {
                if (parents[i] < 0) continue;
                CelestialBody b = bodies[i], p = bodies[parents[i]];
                OrbitalElements el = OrbitalMechanics.FromState(b.Position - p.Position, b.Velocity - p.Velocity,
                    PhysicalConstants.G * (p.Mass + b.Mass));
                list.Add(new Dictionary<string, object>
                {
                    { "id", b.Id }, { "parent", p.Id }, { "semiMajorAxis", el.SemiMajorAxis }, { "eccentricity", el.Eccentricity },
                    { "inclination", el.Inclination }, { "period", el.Period }
                });
            }
            return list;
        }

        // ------------------------------------------------------------------ decode

        public static DecodeResult Decode(string text)
        {
            DecodeResult r = new DecodeResult();
            try
            {
                if (string.IsNullOrEmpty(text)) return Fail(r, "The file is empty.");
                int newline = text.IndexOf('\n');
                string[] header = (newline < 0 ? text : text.Substring(0, newline)).Trim().Split(' ');
                if (header.Length != 3 || header[0] != Magic) return Fail(r, "This is not a Cosmos Sandbox save file.");
                int version;
                if (!int.TryParse(header[1], NumberStyles.Integer, Inv, out version) || version < 1) return Fail(r, "Unknown save version.");
                if (version > Version) return Fail(r, "Made by a newer version of Cosmos Sandbox (save format " + version + ").");
                string json = newline < 0 ? "" : text.Substring(newline + 1);
                if (Checksum(json).ToString("x16", Inv) != header[2]) return Fail(r, "The file is damaged (checksum mismatch).");

                Dictionary<string, object> root = Json.Parse(json) as Dictionary<string, object>;
                if (root == null) return Fail(r, "The file is damaged (no document).");
                // Future format changes: convert older 'root' layouts here, based on 'version'.
                r.Data = DecodeRoot(root, r.Warnings);
                return r;
            }
            catch (Exception e) { return Fail(r, "The file is damaged: " + e.Message); }
        }

        static DecodeResult Fail(DecodeResult r, string error) { r.Data = null; r.Error = error; return r; }

        static SaveData DecodeRoot(Dictionary<string, object> root, List<string> warnings)
        {
            SaveData d = new SaveData();
            d.Name = Str(root, "name", d.Name);
            d.PresetId = Str(root, "preset", "");
            d.CreatedUtc = Date(root, "created", d.CreatedUtc);
            d.ModifiedUtc = Date(root, "modified", d.ModifiedUtc);

            Dictionary<string, object> world = Map(root, "world");
            if (world == null) throw new FormatException("missing world data");
            d.World.Name = Str(world, "name", "Untitled Simulation");
            double simTime = Num(world, "simTime", 0.0);
            d.World.SimTime = IsFinite(simTime) ? simTime : 0.0;
            d.World.NextId = Int(world, "nextId", 1);
            List<object> bodies = Value(world, "bodies") as List<object>;
            if (bodies == null) throw new FormatException("missing body list");
            if (bodies.Count > MaxBodiesInFile) throw new FormatException("too many bodies (" + bodies.Count + ")");
            HashSet<int> ids = new HashSet<int>();
            for (int i = 0; i < bodies.Count; i++)
            {
                CelestialBody b = DecodeBody(bodies[i] as Dictionary<string, object>);
                if (b == null || b.Id <= 0 || !ids.Add(b.Id)) { warnings.Add("Skipped an invalid object (#" + (i + 1) + ")."); continue; }
                d.World.Bodies.Add(b);
            }
            if (bodies.Count > 0 && d.World.Bodies.Count == 0) throw new FormatException("no usable objects");

            Dictionary<string, object> s = Map(root, "settings") ?? new Dictionary<string, object>();
            double speed = Num(s, "speed", d.Speed);
            d.Speed = IsFinite(speed) ? Math.Max(0.01, Math.Min(1e8, speed)) : 1e5;
            d.Paused = Bool(s, "paused", false);
            d.PhysicsAccuracy = Math.Max(0, Math.Min(3, Int(s, "accuracy", d.PhysicsAccuracy)));
            d.Collisions = Bool(s, "collisions", true);
            d.MaxBodies = Math.Max(20, Math.Min(1000, Int(s, "maxBodies", d.MaxBodies)));

            Dictionary<string, object> v = Map(root, "view") ?? new Dictionary<string, object>();
            d.SelectedId = Int(v, "selected", -1);
            d.FollowId = Int(v, "follow", -1);
            Vec3d focus;
            d.CameraFocus = TryVec(v, "focus", out focus) ? focus : Vec3d.Zero;
            double dist = Num(v, "distance", d.CameraDistance);
            d.CameraDistance = IsFinite(dist) && dist > 0.0 ? dist : 5e11;
            float yaw = (float)Num(v, "yaw", -1.2), pitch = (float)Num(v, "pitch", 0.45);
            d.CameraYaw = float.IsNaN(yaw) || float.IsInfinity(yaw) ? -1.2f : yaw;
            d.CameraPitch = float.IsNaN(pitch) ? 0.45f : Math.Max(-1.55f, Math.Min(1.55f, pitch));
            return d;
        }

        /// <summary>Returns null if a value the physics needs is missing or invalid; optional values fall back to defaults.</summary>
        static CelestialBody DecodeBody(Dictionary<string, object> m)
        {
            if (m == null) return null;
            CelestialBody b = new CelestialBody();
            b.Id = Int(m, "id", 0);
            b.Name = Str(m, "name", b.Name);
            b.Kind = Enumeration(m, "kind", b.Kind);
            b.Class = Enumeration(m, "class", b.Class);
            b.Stage = Enumeration(m, "stage", b.Stage);
            b.Mass = Num(m, "mass", double.NaN);
            b.Radius = Num(m, "radius", double.NaN);
            Vec3d pos, vel;
            if (!TryVec(m, "pos", out pos) || !TryVec(m, "vel", out vel)) return null;
            if (!(b.Mass >= 0.0) || !IsFinite(b.Mass) || !(b.Radius > 0.0) || !IsFinite(b.Radius)) return null;
            b.Position = pos;
            b.Velocity = vel;
            b.RotationPeriod = Finite(m, "rotationPeriod", b.RotationPeriod);
            b.AxialTiltDegrees = Finite(m, "tilt", b.AxialTiltDegrees);
            b.SpinPhase = Finite(m, "spinPhase", b.SpinPhase);
            b.Albedo = Math.Max(0.0, Math.Min(1.0, Finite(m, "albedo", b.Albedo)));
            b.Temperature = Math.Max(0.0, Finite(m, "temperature", b.Temperature));
            b.Luminosity = Math.Max(0.0, Finite(m, "luminosity", b.Luminosity));
            b.AgeYears = Math.Max(0.0, Finite(m, "age", b.AgeYears));
            b.AppearanceSeed = Int(m, "seed", b.AppearanceSeed);
            b.AppearanceVariant = Math.Max(0, Int(m, "variant", b.AppearanceVariant));
            b.AtmosphereGlow = (float)Finite(m, "atmosphereGlow", b.AtmosphereGlow);
            List<object> c = Value(m, "atmosphereColor") as List<object>;
            if (c != null && c.Count == 3 && c[0] is double && c[1] is double && c[2] is double)
                b.AtmosphereColor = new Rgb((float)(double)c[0], (float)(double)c[1], (float)(double)c[2]);
            b.CloudCover = (float)Finite(m, "cloudCover", b.CloudCover);
            b.CloudOpacity = (float)Finite(m, "cloudOpacity", b.CloudOpacity);
            b.NightLights = (float)Finite(m, "nightLights", b.NightLights);
            b.RingInner = (float)Finite(m, "ringInner", b.RingInner);
            b.RingOuter = (float)Finite(m, "ringOuter", b.RingOuter);
            b.RingOpacity = (float)Finite(m, "ringOpacity", b.RingOpacity);
            b.TextureKey = Str(m, "texture", "");
            b.ParentHintId = Int(m, "parentHint", -1);
            return b;
        }

        // ------------------------------------------------------------------ tolerant readers

        static bool IsFinite(double d) { return !double.IsNaN(d) && !double.IsInfinity(d); }
        static object Value(Dictionary<string, object> m, string k) { object v; return m.TryGetValue(k, out v) ? v : null; }
        static Dictionary<string, object> Map(Dictionary<string, object> m, string k) { return Value(m, k) as Dictionary<string, object>; }
        static string Str(Dictionary<string, object> m, string k, string fallback) { return Value(m, k) as string ?? fallback; }
        static double Num(Dictionary<string, object> m, string k, double fallback) { object v = Value(m, k); return v is double ? (double)v : fallback; }
        static double Finite(Dictionary<string, object> m, string k, double fallback) { double d = Num(m, k, fallback); return IsFinite(d) ? d : fallback; }
        static bool Bool(Dictionary<string, object> m, string k, bool fallback) { object v = Value(m, k); return v is bool ? (bool)v : fallback; }

        static int Int(Dictionary<string, object> m, string k, int fallback)
        {
            double d = Num(m, k, fallback);
            return d >= int.MinValue && d <= int.MaxValue ? (int)d : fallback;
        }

        static T Enumeration<T>(Dictionary<string, object> m, string k, T fallback) where T : struct
        {
            object boxed = Enum.ToObject(typeof(T), Int(m, k, -1));
            return Enum.IsDefined(typeof(T), boxed) ? (T)boxed : fallback;
        }

        static bool TryVec(Dictionary<string, object> m, string k, out Vec3d v)
        {
            v = Vec3d.Zero;
            List<object> l = Value(m, k) as List<object>;
            if (l == null || l.Count != 3 || !(l[0] is double) || !(l[1] is double) || !(l[2] is double)) return false;
            v = new Vec3d((double)l[0], (double)l[1], (double)l[2]);
            return v.IsFinite;
        }

        static DateTime Date(Dictionary<string, object> m, string k, DateTime fallback)
        {
            DateTime t;
            return DateTime.TryParse(Str(m, k, ""), Inv, DateTimeStyles.RoundtripKind, out t) ? t : fallback;
        }
    }
}
