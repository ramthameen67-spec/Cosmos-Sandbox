using System;
using System.Collections.Generic;
using Cosmos.Simulation;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Cosmos.Runtime
{
    /// <summary>Predicted (osculating) orbits as constant-pixel-width ribbons, brightest just behind each body.</summary>
    public sealed class OrbitRenderer : IDisposable
    {
        readonly GameObject go;
        readonly Mesh mesh;
        readonly Material material;
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Color32> colors = new List<Color32>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int> tris = new List<int>();
        readonly List<Vec3d> path = new List<Vec3d>();
        readonly List<Vector3> points = new List<Vector3>();
        int[] parents = new int[0];
        int age;

        public OrbitRenderer()
        {
            go = new GameObject("Cosmos Orbits");
            mesh = new Mesh { name = "Orbits", indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            material = Materials.Create("CosmosRibbon");
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        /// <summary>Index of the body each body orbits (-1 = none), refreshed periodically.</summary>
        public int[] Parents(SimulationWorld world)
        {
            if (parents.Length != world.Bodies.Count || ++age >= 15)
            {
                parents = OrbitalMechanics.ResolveParents(world.Bodies);
                age = 0;
            }
            return parents;
        }

        public void Invalidate() { age = 1000; }

        public void Rebuild(SimulationWorld world, ViewFrame f, int selectedId, int samples, bool visible)
        {
            verts.Clear(); colors.Clear(); uvs.Clear(); tris.Clear();
            int[] par = Parents(world);
            if (visible)
            {
                for (int i = 0; i < world.Bodies.Count && i < par.Length; i++)
                {
                    if (par[i] < 0 || par[i] >= world.Bodies.Count) continue;
                    CelestialBody b = world.Bodies[i];
                    CelestialBody p = world.Bodies[par[i]];
                    Vec3d r = b.Position - p.Position;
                    Vec3d v = b.Velocity - p.Velocity;
                    OrbitalElements el = OrbitalMechanics.FromState(r, v, PhysicalConstants.G * (p.Mass + b.Mass));
                    bool selected = b.Id == selectedId;
                    double size = el.IsBound ? el.SemiMajorAxis : el.Periapsis * 3.0;
                    float sizeView = (float)Math.Min(size / f.MetersPerUnit, 1e6);
                    float depth = f.Depth(f.Point(p.Position));
                    if (!selected && depth > sizeView && sizeView < 6f * f.PixelSize(depth)) continue;   // too small to see
                    bool fade = BuildPath(el, r, samples);
                    Append(f, p.Position, ColorFor(b, selected), selected ? 2.6f : 1.5f, fade);
                }
            }
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
        }

        static Color ColorFor(CelestialBody b, bool selected)
        {
            if (selected) return new Color(0.62f, 0.58f, 1.0f, 1.0f);
            switch (b.Kind)
            {
                case BodyKind.Star: return new Color(1.0f, 0.80f, 0.45f, 0.65f);
                case BodyKind.Moon: return new Color(0.75f, 0.78f, 0.88f, 0.55f);
                case BodyKind.Asteroid: return new Color(0.65f, 0.60f, 0.55f, 0.45f);
                case BodyKind.DwarfPlanet: return new Color(0.80f, 0.62f, 0.50f, 0.55f);
                default: return new Color(0.42f, 0.62f, 1.0f, 0.65f);
            }
        }

        /// <summary>Fills 'path' with positions relative to the parent. Returns true if the path is a closed orbit (fades).</summary>
        bool BuildPath(OrbitalElements el, Vec3d rel, int samples)
        {
            path.Clear();
            Vec3d P, Q;
            OrbitalMechanics.PerifocalBasis(el.Inclination, el.LongitudeOfAscendingNode, el.ArgumentOfPeriapsis, out P, out Q);
            double e = el.Eccentricity;
            if (el.IsBound && e < 0.999)
            {
                double a = el.SemiMajorAxis, minor = a * Math.Sqrt(1.0 - e * e);
                double e0 = OrbitalMechanics.TrueToEccentric(el.TrueAnomaly, e);
                for (int k = 0; k <= samples; k++)
                {
                    double t = (double)k / samples;
                    double s = t - Math.Sin(2.0 * Math.PI * t) / (2.0 * Math.PI);    // dense next to the body (both ends)
                    double ecc = e0 - 2.0 * Math.PI * s;                              // walk backwards in time
                    path.Add(P * (a * (Math.Cos(ecc) - e)) + Q * (minor * Math.Sin(ecc)));
                }
                return true;
            }
            double sl = el.AngularMomentum * el.AngularMomentum / el.Mu;          // semi-latus rectum
            double limit = Math.Max(rel.Magnitude * 4.0, el.Periapsis * 20.0);
            double cosLimit = e > 1e-9 ? Math.Max(-1.0, Math.Min(1.0, (sl / limit - 1.0) / e)) : -1.0;
            double nuMax = Math.Acos(cosLimit);
            for (int k = 0; k <= samples; k++)
            {
                double nu = -nuMax + 2.0 * nuMax * k / samples;
                double rr = sl / (1.0 + e * Math.Cos(nu));
                path.Add(P * (rr * Math.Cos(nu)) + Q * (rr * Math.Sin(nu)));
            }
            return false;
        }

        void Append(ViewFrame f, Vec3d parent, Color color, float pixelWidth, bool fade)
        {
            points.Clear();
            for (int k = 0; k < path.Count; k++) points.Add(f.Point(parent + path[k]));
            int n = points.Count;
            int start = verts.Count;
            for (int k = 0; k < n; k++)
            {
                Vector3 cur = points[k];
                Vector3 tangent = points[Mathf.Min(k + 1, n - 1)] - points[Mathf.Max(k - 1, 0)];
                Vector3 view = cur - f.CameraPosition;
                Vector3 side = Vector3.Cross(tangent, view).normalized;
                float depth = Vector3.Dot(view, f.CameraForward);
                float half = depth > 0f ? pixelWidth * 0.5f * f.PixelSize(depth) : 0f;
                float alpha = fade ? Mathf.Lerp(0.95f, 0.14f, (float)k / (n - 1)) : 0.55f;
                Color32 c = new Color(color.r, color.g, color.b, color.a * (depth > 0f ? alpha : 0f));
                verts.Add(cur - side * half); verts.Add(cur + side * half);
                colors.Add(c); colors.Add(c);
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f));
                if (k == 0) continue;
                int i = start + (k - 1) * 2;
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 3);
                tris.Add(i); tris.Add(i + 3); tris.Add(i + 2);
            }
        }

        public void Dispose()
        {
            Object.Destroy(go);
            Object.Destroy(mesh);
            Object.Destroy(material);
        }
    }
}
