using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Cosmos.Simulation
{
    /// <summary>Raised when two bodies touch and are merged. Used by the UI/VFX layer to explain what happened.</summary>
    public struct CollisionEvent
    {
        public int SurvivorId;
        public int AbsorbedId;
        public string SurvivorName;
        public string AbsorbedName;
        public Vec3d Position;
        public double RelativeSpeed;   // m/s at contact
        public double ImpactEnergy;    // J, kinetic energy in the centre-of-momentum frame
        public double AbsorbedMass;    // kg
        public double SimTime;         // s
    }

    /// <summary>
    /// Newtonian N-body world. Integrator: kick-drift-kick leapfrog (2nd order, symplectic for a fixed step) with a
    /// per-step adaptive timestep dt = eta * min_pairs( sqrt(r^3 / (G (mi + mj))), r / |dv| ).
    /// Gravity is direct pair summation O(N^2). Collisions: perfectly inelastic merge (momentum and mass conserved);
    /// fragmentation, craters and debris arrive in Phase 2.
    /// There are no artificial "keep it in orbit" forces anywhere: only F = G m1 m2 / r^2.
    /// </summary>
    public sealed class SimulationWorld
    {
        const double G = PhysicalConstants.G;

        public readonly List<CelestialBody> Bodies = new List<CelestialBody>();
        public SimulationSettings Settings = new SimulationSettings();
        public string Name = "Untitled Simulation";

        public double SimTime { get; private set; }
        public int LastSubsteps { get; private set; }
        public double LastAdvancedSeconds { get; private set; }
        public bool LastAdvanceLimited { get; private set; }

        public event Action<CelestialBody> BodyAdded;
        public event Action<CelestialBody> BodyRemoved;
        public event Action<CollisionEvent> CollisionOccurred;
        /// <summary>Raised once per Advance() just before the first collision is resolved, while Bodies still hold the
        /// pre-impact state (that is what lets undo rewind a collision).</summary>
        public event Action CollisionImminent;
        public event Action<string> Warning;

        readonly Dictionary<int, CelestialBody> byId = new Dictionary<int, CelestialBody>();
        int nextId = 1;

        // Working arrays (structure-of-arrays for speed; Bodies stay the source of truth between calls).
        double[] px = new double[16], py = new double[16], pz = new double[16];
        double[] vx = new double[16], vy = new double[16], vz = new double[16];
        double[] ax = new double[16], ay = new double[16], az = new double[16];
        double[] mass = new double[16], rad = new double[16];
        int n;

        // ------------------------------------------------------------------ body management

        public CelestialBody Add(CelestialBody body)
        {
            if (body == null) return null;
            if (Bodies.Count >= Settings.MaxBodies)
            {
                RaiseWarning("Body limit reached (" + Settings.MaxBodies + "). Raise it in Settings > Simulation.");
                return null;
            }
            if (!(body.Mass >= 0.0) || !(body.Radius > 0.0) || !body.Position.IsFinite || !body.Velocity.IsFinite)
            {
                RaiseWarning("Rejected '" + body.Name + "': mass, radius, position and velocity must be finite (radius > 0).");
                return null;
            }
            body.Id = nextId++;
            Bodies.Add(body);
            byId[body.Id] = body;
            if (BodyAdded != null) BodyAdded(body);
            return body;
        }

        public bool Remove(int id)
        {
            CelestialBody b;
            if (!byId.TryGetValue(id, out b)) return false;
            byId.Remove(id);
            Bodies.Remove(b);
            for (int i = 0; i < Bodies.Count; i++)
                if (Bodies[i].ParentHintId == id) Bodies[i].ParentHintId = -1;
            if (BodyRemoved != null) BodyRemoved(b);
            return true;
        }

        public CelestialBody Get(int id)
        {
            CelestialBody b;
            return byId.TryGetValue(id, out b) ? b : null;
        }

        /// <summary>The id the next added body will get.</summary>
        public int NextId { get { return nextId; } }

        /// <summary>
        /// Replaces every body with a copy of <paramref name="state"/>, keeping ids (undo/redo and loading). Ignores
        /// MaxBodies on purpose: restoring a world must never silently drop objects.
        /// </summary>
        public void Restore(IList<CelestialBody> state, double simTime, int minNextId)
        {
            Dictionary<int, CelestialBody> old = new Dictionary<int, CelestialBody>(byId);
            Bodies.Clear();
            byId.Clear();
            int maxId = 0;
            for (int i = 0; i < state.Count; i++)
            {
                CelestialBody c = state[i].Clone();
                if (c.Id <= 0 || byId.ContainsKey(c.Id)) continue;
                Bodies.Add(c);
                byId[c.Id] = c;
                maxId = Math.Max(maxId, c.Id);
            }
            nextId = Math.Max(Math.Max(nextId, minNextId), maxId + 1);
            SimTime = simTime;
            LastSubsteps = 0;
            LastAdvancedSeconds = 0.0;
            LastAdvanceLimited = false;
            if (BodyRemoved != null)
                foreach (KeyValuePair<int, CelestialBody> kv in old)
                    if (!byId.ContainsKey(kv.Key)) BodyRemoved(kv.Value);
            if (BodyAdded != null)
                for (int i = 0; i < Bodies.Count; i++)
                    if (!old.ContainsKey(Bodies[i].Id)) BodyAdded(Bodies[i]);
        }

        void RaiseWarning(string message) { if (Warning != null) Warning(message); }

        // ------------------------------------------------------------------ integration

        void EnsureCapacity(int count)
        {
            if (px.Length >= count) return;
            int cap = Math.Max(count, px.Length * 2);
            Array.Resize(ref px, cap); Array.Resize(ref py, cap); Array.Resize(ref pz, cap);
            Array.Resize(ref vx, cap); Array.Resize(ref vy, cap); Array.Resize(ref vz, cap);
            Array.Resize(ref ax, cap); Array.Resize(ref ay, cap); Array.Resize(ref az, cap);
            Array.Resize(ref mass, cap); Array.Resize(ref rad, cap);
        }

        void Pull()
        {
            n = Bodies.Count;
            EnsureCapacity(n);
            for (int i = 0; i < n; i++)
            {
                CelestialBody b = Bodies[i];
                px[i] = b.Position.x; py[i] = b.Position.y; pz[i] = b.Position.z;
                vx[i] = b.Velocity.x; vy[i] = b.Velocity.y; vz[i] = b.Velocity.z;
                mass[i] = b.Mass; rad[i] = b.Radius;
            }
        }

        void Push()
        {
            for (int i = 0; i < n; i++)
            {
                CelestialBody b = Bodies[i];
                b.Position = new Vec3d(px[i], py[i], pz[i]);
                b.Velocity = new Vec3d(vx[i], vy[i], vz[i]);
            }
        }

        /// <summary>Direct-summation accelerations plus the shortest pairwise timescale (s^2) used to pick the next step.</summary>
        void ComputeAccelerations(out double minTau2, out bool overlap)
        {
            minTau2 = double.PositiveInfinity;
            overlap = false;
            for (int i = 0; i < n; i++) { ax[i] = 0.0; ay[i] = 0.0; az[i] = 0.0; }

            for (int i = 0; i < n - 1; i++)
            {
                double mi = mass[i];
                for (int j = i + 1; j < n; j++)
                {
                    double dx = px[j] - px[i], dy = py[j] - py[i], dz = pz[j] - pz[i];
                    double r2 = dx * dx + dy * dy + dz * dz;
                    double rr = rad[i] + rad[j];

                    // Tiny softening (1e-3 of the contact distance) only guards against division by zero; it changes
                    // the force by < 1e-6 relative outside the touching distance.
                    double s2 = r2 + 1e-6 * rr * rr + 1e-9;
                    double invR = 1.0 / Math.Sqrt(s2);
                    double invR3 = invR * invR * invR;
                    double mj = mass[j];
                    double fi = G * mj * invR3;
                    double fj = G * mi * invR3;
                    ax[i] += dx * fi; ay[i] += dy * fi; az[i] += dz * fi;
                    ax[j] -= dx * fj; ay[j] -= dy * fj; az[j] -= dz * fj;

                    double mt = mi + mj;
                    if (mt > 0.0)
                    {
                        double r = Math.Sqrt(r2);
                        double tau2 = r2 * r / (G * mt);
                        if (tau2 < minTau2) minTau2 = tau2;
                        double dvx = vx[j] - vx[i], dvy = vy[j] - vy[i], dvz = vz[j] - vz[i];
                        double dv2 = dvx * dvx + dvy * dvy + dvz * dvz;
                        if (dv2 > 0.0)
                        {
                            double tv2 = r2 / dv2;
                            if (tv2 < minTau2) minTau2 = tv2;
                        }
                    }
                    if (r2 < rr * rr) overlap = true;
                }
            }
        }

        /// <summary>
        /// Advances the simulation by up to <paramref name="seconds"/> of simulated time and returns how much was
        /// actually simulated. If the wall-clock budget or step cap is hit first, the remainder is dropped (the caller
        /// shows a "physics-limited" warning) instead of spiralling into ever-larger frames.
        /// </summary>
        public double Advance(double seconds)
        {
            LastSubsteps = 0;
            LastAdvancedSeconds = 0.0;
            LastAdvanceLimited = false;
            if (!(seconds > 0.0) || Bodies.Count == 0) return 0.0;

            Pull();
            double minTau2;
            bool overlap;
            ComputeAccelerations(out minTau2, out overlap);

            double eta = Settings.TimestepAccuracy;
            long start = Stopwatch.GetTimestamp();
            double budgetTicks = Settings.MaxAdvanceMilliseconds > 0.0
                ? Settings.MaxAdvanceMilliseconds * 1e-3 * Stopwatch.Frequency
                : double.PositiveInfinity;

            double done = 0.0;
            int steps = 0;
            bool announced = false;
            while (done < seconds && steps < Settings.MaxStepsPerAdvance)
            {
                double remaining = seconds - done;
                double dt = eta * Math.Sqrt(minTau2);           // Infinity when there is no pair
                if (dt > remaining) dt = remaining;
                if (dt < Settings.MinSubstepSeconds) dt = Math.Min(Settings.MinSubstepSeconds, remaining);
                double half = 0.5 * dt;

                for (int i = 0; i < n; i++) { vx[i] += ax[i] * half; vy[i] += ay[i] * half; vz[i] += az[i] * half; }
                for (int i = 0; i < n; i++) { px[i] += vx[i] * dt; py[i] += vy[i] * dt; pz[i] += vz[i] * dt; }
                ComputeAccelerations(out minTau2, out overlap);
                for (int i = 0; i < n; i++) { vx[i] += ax[i] * half; vy[i] += ay[i] * half; vz[i] += az[i] * half; }

                done += dt;
                steps++;

                if (overlap && Settings.EnableCollisions)
                {
                    if (!announced && CollisionImminent != null) { announced = true; CollisionImminent(); }
                    Push();
                    if (ResolveCollisions(SimTime + done))
                    {
                        Pull();
                        ComputeAccelerations(out minTau2, out overlap);
                    }
                }

                if ((steps & 15) == 0 && (Stopwatch.GetTimestamp() - start) > budgetTicks) break;
            }

            Push();
            SimTime += done;
            LastSubsteps = steps;
            LastAdvancedSeconds = done;
            LastAdvanceLimited = done < seconds;
            RemoveInvalidBodies();
            return done;
        }

        void RemoveInvalidBodies()
        {
            for (int i = Bodies.Count - 1; i >= 0; i--)
            {
                CelestialBody b = Bodies[i];
                if (!b.Position.IsFinite || !b.Velocity.IsFinite)
                {
                    RaiseWarning("'" + b.Name + "' reached a numerically invalid state and was removed.");
                    Remove(b.Id);
                }
            }
        }

        // ------------------------------------------------------------------ collisions (Phase 1: perfectly inelastic merge)

        bool ResolveCollisions(double timeNow)
        {
            bool any = false;
            bool again = true;
            while (again)
            {
                again = false;
                for (int i = 0; i < Bodies.Count && !again; i++)
                {
                    for (int j = i + 1; j < Bodies.Count; j++)
                    {
                        CelestialBody a = Bodies[i];
                        CelestialBody b = Bodies[j];
                        double rr = a.Radius + b.Radius;
                        if ((a.Position - b.Position).SqrMagnitude < rr * rr)
                        {
                            Merge(a, b, timeNow);
                            any = true;
                            again = true;
                            break;
                        }
                    }
                }
            }
            return any;
        }

        void Merge(CelestialBody a, CelestialBody b, double timeNow)
        {
            CelestialBody keep = a.Mass >= b.Mass ? a : b;
            // Whatever falls into a black hole becomes part of the black hole, even a heavier star.
            if (a.Kind == BodyKind.BlackHole && b.Kind != BodyKind.BlackHole) keep = a;
            else if (b.Kind == BodyKind.BlackHole && a.Kind != BodyKind.BlackHole) keep = b;
            CelestialBody gone = keep == a ? b : a;

            double mTotal = keep.Mass + gone.Mass;
            double relSpeed = (keep.Velocity - gone.Velocity).Magnitude;
            double reduced = mTotal > 0.0 ? keep.Mass * gone.Mass / mTotal : 0.0;

            CollisionEvent ev = new CollisionEvent();
            ev.SurvivorId = keep.Id;
            ev.AbsorbedId = gone.Id;
            ev.SurvivorName = keep.Name;
            ev.AbsorbedName = gone.Name;
            ev.RelativeSpeed = relSpeed;
            ev.ImpactEnergy = 0.5 * reduced * relSpeed * relSpeed;
            ev.AbsorbedMass = gone.Mass;
            ev.SimTime = timeNow;

            if (mTotal > 0.0)
            {
                keep.Position = (keep.Position * keep.Mass + gone.Position * gone.Mass) / mTotal;   // centre of mass
                keep.Velocity = (keep.Velocity * keep.Mass + gone.Velocity * gone.Mass) / mTotal;   // momentum conserved
            }
            ev.Position = keep.Position;

            // Combined volume (R^3 adds), so the merged body is never smaller than either parent.
            keep.Radius = keep.Kind == BodyKind.BlackHole
                ? BodyFactory.SchwarzschildRadius(mTotal)
                : Math.Pow(keep.Radius * keep.Radius * keep.Radius + gone.Radius * gone.Radius * gone.Radius, 1.0 / 3.0);
            keep.Mass = mTotal;

            Remove(gone.Id);
            if (CollisionOccurred != null) CollisionOccurred(ev);
        }

        // ------------------------------------------------------------------ diagnostics

        public double TotalMass()
        {
            double m = 0.0;
            for (int i = 0; i < Bodies.Count; i++) m += Bodies[i].Mass;
            return m;
        }

        public double TotalEnergy()
        {
            double ke = 0.0, pe = 0.0;
            int c = Bodies.Count;
            for (int i = 0; i < c; i++)
            {
                CelestialBody a = Bodies[i];
                ke += 0.5 * a.Mass * a.Velocity.SqrMagnitude;
                for (int j = i + 1; j < c; j++)
                {
                    CelestialBody b = Bodies[j];
                    double d = (a.Position - b.Position).Magnitude;
                    if (d > 0.0) pe -= G * a.Mass * b.Mass / d;
                }
            }
            return ke + pe;
        }

        public Vec3d TotalMomentum()
        {
            Vec3d p = Vec3d.Zero;
            for (int i = 0; i < Bodies.Count; i++) p += Bodies[i].Velocity * Bodies[i].Mass;
            return p;
        }

        public Vec3d TotalAngularMomentum()
        {
            Vec3d l = Vec3d.Zero;
            for (int i = 0; i < Bodies.Count; i++) l += Vec3d.Cross(Bodies[i].Position, Bodies[i].Velocity) * Bodies[i].Mass;
            return l;
        }

        public Vec3d CenterOfMass()
        {
            double m = TotalMass();
            if (m <= 0.0) return Vec3d.Zero;
            Vec3d c = Vec3d.Zero;
            for (int i = 0; i < Bodies.Count; i++) c += Bodies[i].Position * Bodies[i].Mass;
            return c / m;
        }

        /// <summary>Shifts everything so the barycentre sits at the origin and the total momentum is zero.</summary>
        public void RecenterToBarycenter()
        {
            double m = TotalMass();
            if (m <= 0.0) return;
            Vec3d pos = CenterOfMass();
            Vec3d vel = TotalMomentum() / m;
            for (int i = 0; i < Bodies.Count; i++)
            {
                Bodies[i].Position = Bodies[i].Position - pos;
                Bodies[i].Velocity = Bodies[i].Velocity - vel;
            }
        }

        /// <summary>Resets the clock (used when a preset/world is freshly built).</summary>
        public void ResetClock() { SimTime = 0.0; }
    }
}
