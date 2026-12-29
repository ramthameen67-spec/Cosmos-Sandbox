using System.Collections.Generic;
using Cosmos.Procedural;
using UnityEngine;

namespace Cosmos.Runtime
{
    /// <summary>Generated meshes. Sphere UVs match the procedural generators: u = longitude / 2pi, v = 0 at the north pole.</summary>
    public static class Meshes
    {
        public static Mesh Sphere(int lonSegments)
        {
            int latSegments = Mathf.Max(8, lonSegments / 2);
            List<Vector3> v = new List<Vector3>();
            List<Vector2> uv = new List<Vector2>();
            for (int j = 0; j <= latSegments; j++)
            {
                float lat = Mathf.PI * 0.5f - Mathf.PI * j / latSegments;
                float y = Mathf.Sin(lat), c = Mathf.Cos(lat);
                for (int i = 0; i <= lonSegments; i++)
                {
                    float lon = 2f * Mathf.PI * i / lonSegments;
                    v.Add(new Vector3(c * Mathf.Cos(lon), y, c * Mathf.Sin(lon)));
                    uv.Add(new Vector2((float)i / lonSegments, (float)j / latSegments));
                }
            }
            List<int> t = new List<int>();
            int row = lonSegments + 1;
            for (int j = 0; j < latSegments; j++)
                for (int i = 0; i < lonSegments; i++)
                {
                    int a = j * row + i, b = a + 1, c2 = a + row, d = c2 + 1;
                    t.Add(a); t.Add(b); t.Add(d);
                    t.Add(a); t.Add(d); t.Add(c2);
                }
            Mesh m = new Mesh { name = "CosmosSphere" + lonSegments };
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetNormals(v);
            m.SetTriangles(t, 0);
            return m;
        }

        /// <summary>Irregular asteroid: a displaced sphere with lumpy, faceted relief.</summary>
        public static Mesh Rock(int seed)
        {
            Mesh m = Sphere(64);
            Noise3D n = new Noise3D(seed);
            Vector3[] v = m.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 p = v[i];
                double lump = n.Fbm(p.x * 1.3, p.y * 1.3, p.z * 1.3, 4);
                double rough = n.Ridged(p.x * 3.5, p.y * 3.5, p.z * 3.5, 4);
                float r = 1f + (float)(lump * 1.6) + (float)((rough - 0.45) * 0.18);
                v[i] = p * Mathf.Clamp(r, 0.55f, 1.45f);
            }
            m.vertices = v;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Flat ring in the XZ plane; uv.x runs from the inner (0) to the outer (1) edge.</summary>
        public static Mesh Annulus(float inner, float outer, int segments)
        {
            List<Vector3> v = new List<Vector3>();
            List<Vector3> nrm = new List<Vector3>();
            List<Vector2> uv = new List<Vector2>();
            for (int i = 0; i <= segments; i++)
            {
                float a = 2f * Mathf.PI * i / segments;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(d * inner); uv.Add(new Vector2(0f, (float)i / segments)); nrm.Add(Vector3.up);
                v.Add(d * outer); uv.Add(new Vector2(1f, (float)i / segments)); nrm.Add(Vector3.up);
            }
            List<int> t = new List<int>();
            for (int i = 0; i < segments; i++)
            {
                int a = i * 2;
                t.Add(a); t.Add(a + 1); t.Add(a + 3);
                t.Add(a); t.Add(a + 3); t.Add(a + 2);
            }
            Mesh m = new Mesh { name = "CosmosRing" };
            m.SetVertices(v);
            m.SetNormals(nrm);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            return m;
        }

        public static Mesh Quad()
        {
            Mesh m = new Mesh { name = "CosmosQuad" };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateNormals();
            return m;
        }
    }
}
