using System;
using System.Collections.Generic;

namespace Cosmos.Simulation
{
    /// <summary>Classical (Keplerian) orbital elements of one body relative to a parent. Angles in radians, SI units.</summary>
    public struct OrbitalElements
    {
        public double Mu;                        // G * (M_parent + m_body)
        public double SemiMajorAxis;             // m; negative for hyperbolic, +Infinity for parabolic
        public double Eccentricity;
        public double Inclination;               // 0..pi
        public double LongitudeOfAscendingNode;  // 0..2pi
        public double ArgumentOfPeriapsis;       // 0..2pi
        public double TrueAnomaly;               // 0..2pi
        public double SpecificEnergy;            // J/kg
        public double AngularMomentum;           // m^2/s (specific)
        public double Periapsis;                 // m (distance from parent centre)
        public double Apoapsis;                  // m, +Infinity when unbound
        public double Period;                    // s, +Infinity when unbound
        public bool IsBound;
    }

    /// <summary>
    /// Two-body orbital mechanics helpers. Frame: right-handed, reference plane = XY, +Z north.
    /// These describe the OSCULATING orbit (what the orbit would be if only the parent acted from now on);
    /// the N-body integrator is what actually moves the bodies.
    /// </summary>
    public static class OrbitalMechanics
    {
        const double TwoPi = 2.0 * Math.PI;
        const double Eps = 1e-10;

        public static double NormalizeAngle(double a)
        {
            a = a % TwoPi;
            if (a < 0.0) a += TwoPi;
            return a;
        }

        static double Clamp1(double x) { return x < -1.0 ? -1.0 : (x > 1.0 ? 1.0 : x); }

        public static double CircularSpeed(double mu, double distance) { return Math.Sqrt(mu / distance); }
        public static double EscapeSpeed(double mu, double distance) { return Math.Sqrt(2.0 * mu / distance); }

        public static OrbitalElements FromState(Vec3d r, Vec3d v, double mu)
        {
            OrbitalElements el = new OrbitalElements();
            el.Mu = mu;
            double rMag = r.Magnitude;
            Vec3d h = Vec3d.Cross(r, v);
            double hMag = h.Magnitude;
            Vec3d eVec = Vec3d.Cross(v, h) / mu - r / rMag;
            double e = eVec.Magnitude;
            double energy = 0.5 * v.SqrMagnitude - mu / rMag;

            el.Eccentricity = e;
            el.SpecificEnergy = energy;
            el.AngularMomentum = hMag;
            el.IsBound = energy < 0.0;

            double p = hMag * hMag / mu;
            el.Periapsis = p / (1.0 + e);
            if (el.IsBound)
            {
                double a = -mu / (2.0 * energy);
                el.SemiMajorAxis = a;
                el.Apoapsis = a * (1.0 + e);
                el.Period = TwoPi * Math.Sqrt(a * a * a / mu);
            }
            else
            {
                el.SemiMajorAxis = Math.Abs(energy) < 1e-30 ? double.PositiveInfinity : -mu / (2.0 * energy);
                el.Apoapsis = double.PositiveInfinity;
                el.Period = double.PositiveInfinity;
            }

            double cosI = hMag > 0.0 ? h.z / hMag : 1.0;
            el.Inclination = Math.Acos(Clamp1(cosI));

            double nx = -h.y, ny = h.x;                       // node vector = z-hat x h
            double nMag = Math.Sqrt(nx * nx + ny * ny);
            bool equatorial = nMag < Eps * hMag;
            bool circular = e < Eps;

            el.LongitudeOfAscendingNode = equatorial ? 0.0 : NormalizeAngle(Math.Atan2(ny, nx));

            if (circular)
            {
                // Periapsis undefined: measure the anomaly from the ascending node (or the x axis if equatorial).
                el.ArgumentOfPeriapsis = 0.0;
                if (!equatorial)
                {
                    double u = Math.Acos(Clamp1((nx * r.x + ny * r.y) / (nMag * rMag)));
                    if (r.z < 0.0) u = TwoPi - u;
                    el.TrueAnomaly = u;
                }
                else
                {
                    double lon = Math.Atan2(r.y, r.x);
                    if (h.z < 0.0) lon = -lon;
                    el.TrueAnomaly = NormalizeAngle(lon);
                }
            }
            else
            {
                if (!equatorial)
                {
                    double w = Math.Acos(Clamp1((nx * eVec.x + ny * eVec.y) / (nMag * e)));
                    if (eVec.z < 0.0) w = TwoPi - w;
                    el.ArgumentOfPeriapsis = w;
                }
                else
                {
                    double w = Math.Atan2(eVec.y, eVec.x);
                    if (h.z < 0.0) w = -w;
                    el.ArgumentOfPeriapsis = NormalizeAngle(w);
                }
                double nu = Math.Acos(Clamp1(Vec3d.Dot(eVec, r) / (e * rMag)));
                if (Vec3d.Dot(r, v) < 0.0) nu = TwoPi - nu;
                el.TrueAnomaly = nu;
            }
            return el;
        }

        /// <summary>Unit vectors of the orbit's perifocal x (towards periapsis) and y axes, expressed in the reference frame.</summary>
        public static void PerifocalBasis(double inc, double raan, double argp, out Vec3d p, out Vec3d q)
        {
            double cO = Math.Cos(raan), sO = Math.Sin(raan);
            double ci = Math.Cos(inc), si = Math.Sin(inc);
            double cw = Math.Cos(argp), sw = Math.Sin(argp);
            p = new Vec3d(cO * cw - sO * sw * ci, sO * cw + cO * sw * ci, sw * si);
            q = new Vec3d(-cO * sw - sO * cw * ci, -sO * sw + cO * cw * ci, cw * si);
        }

        /// <summary>State vectors relative to the parent. a &gt; 0 for ellipses, a &lt; 0 for hyperbolas (e &gt; 1).</summary>
        public static void ToState(double a, double e, double inc, double raan, double argp, double nu, double mu,
                                   out Vec3d r, out Vec3d v)
        {
            double p = a * (1.0 - e * e);
            double cosNu = Math.Cos(nu), sinNu = Math.Sin(nu);
            double rMag = p / (1.0 + e * cosNu);
            double k = Math.Sqrt(mu / p);
            Vec3d pv, qv;
            PerifocalBasis(inc, raan, argp, out pv, out qv);
            r = pv * (rMag * cosNu) + qv * (rMag * sinNu);
            v = pv * (-k * sinNu) + qv * (k * (e + cosNu));
        }

        /// <summary>Solves Kepler's equation M = E - e sin E (elliptic orbits) with Newton iteration.</summary>
        public static double SolveKepler(double meanAnomaly, double e)
        {
            double M = NormalizeAngle(meanAnomaly);
            if (M > Math.PI) M -= TwoPi;
            double E = e < 0.8 ? M + e * Math.Sin(M) : (M >= 0.0 ? Math.PI : -Math.PI);
            for (int i = 0; i < 100; i++)
            {
                double f = E - e * Math.Sin(E) - M;
                double fp = 1.0 - e * Math.Cos(E);
                double d = f / fp;
                E -= d;
                if (Math.Abs(d) < 1e-14) break;
            }
            return E;
        }

        public static double EccentricToTrue(double E, double e)
        {
            return 2.0 * Math.Atan2(Math.Sqrt(1.0 + e) * Math.Sin(E * 0.5), Math.Sqrt(1.0 - e) * Math.Cos(E * 0.5));
        }

        public static double TrueToEccentric(double nu, double e)
        {
            return 2.0 * Math.Atan2(Math.Sqrt(1.0 - e) * Math.Sin(nu * 0.5), Math.Sqrt(1.0 + e) * Math.Cos(nu * 0.5));
        }

        public static double MeanToTrue(double meanAnomaly, double e) { return EccentricToTrue(SolveKepler(meanAnomaly, e), e); }

        public static double TrueToMean(double nu, double e)
        {
            double E = TrueToEccentric(nu, e);
            return E - e * Math.Sin(E);
        }

        public static double HillRadius(double distanceToPrimary, double secondaryMass, double primaryMass)
        {
            if (primaryMass <= 0.0) return 0.0;
            return distanceToPrimary * Math.Pow(secondaryMass / (3.0 * primaryMass), 1.0 / 3.0);
        }

        /// <summary>
        /// Picks, for each body, the body it is orbiting: the LEAST massive heavier body whose Hill sphere contains it;
        /// otherwise the most massive body in the system (the root, which gets -1). This is a hierarchy heuristic
        /// (Moon -> Earth -> Sun), not a full N-body decomposition.
        /// </summary>
        public static int[] ResolveParents(IList<CelestialBody> bodies)
        {
            int n = bodies.Count;
            int[] parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = -1;
            if (n < 2) return parent;

            int[] order = new int[n];
            for (int i = 0; i < n; i++) order[i] = i;
            Array.Sort(order, delegate (int a, int b)
            {
                int c = bodies[b].Mass.CompareTo(bodies[a].Mass);
                return c != 0 ? c : a.CompareTo(b);
            });

            int root = order[0];
            for (int k = 1; k < n; k++)
            {
                int i = order[k];
                int best = -1;
                double bestMass = double.PositiveInfinity;
                for (int kk = 0; kk < k; kk++)
                {
                    int j = order[kk];
                    if (bodies[j].Mass <= bodies[i].Mass) continue;
                    double d = Vec3d.Distance(bodies[i].Position, bodies[j].Position);
                    double hill;
                    int pj = parent[j];
                    if (pj < 0) hill = double.PositiveInfinity;
                    else hill = HillRadius(Vec3d.Distance(bodies[j].Position, bodies[pj].Position), bodies[j].Mass, bodies[pj].Mass);
                    if (d < hill && bodies[j].Mass < bestMass) { best = j; bestMass = bodies[j].Mass; }
                }
                parent[i] = best >= 0 ? best : root;
            }
            return parent;
        }
    }

    /// <summary>Very small climate helper. Phase 3 replaces this with an atmosphere/greenhouse model.</summary>
    public static class Climate
    {
        /// <summary>
        /// Radiative-equilibrium temperature of a fast-rotating body: T = [(1 - A) S / (4 sigma)]^(1/4), S = sum of L / (4 pi d^2).
        /// No atmosphere / greenhouse effect is included.
        /// </summary>
        public static double EquilibriumTemperature(IList<CelestialBody> bodies, CelestialBody target)
        {
            double flux = 0.0;
            for (int i = 0; i < bodies.Count; i++)
            {
                CelestialBody s = bodies[i];
                if (s == target || s.Luminosity <= 0.0) continue;
                double d2 = (s.Position - target.Position).SqrMagnitude;
                if (d2 <= 0.0) continue;
                flux += s.Luminosity / (4.0 * Math.PI * d2);
            }
            if (flux <= 0.0) return 2.725;
            double t = Math.Pow((1.0 - target.Albedo) * flux / (4.0 * PhysicalConstants.StefanBoltzmann), 0.25);
            return Math.Max(t, 2.725);
        }
    }
}
