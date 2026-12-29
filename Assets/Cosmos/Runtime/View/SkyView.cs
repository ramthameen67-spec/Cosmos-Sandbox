using Cosmos.Procedural;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cosmos.Runtime
{
    /// <summary>Milky Way dome plus colour-accurate point stars, centred on the camera (infinitely distant).</summary>
    public sealed class SkyView
    {
        const float Radius = 500f;
        readonly GameObject root;
        readonly Material domeMaterial;
        readonly Material starMaterial;

        public SkyView(TextureService textures, QualityProfile q)
        {
            root = new GameObject("Cosmos Sky");
            Object.DontDestroyOnLoad(root);

            domeMaterial = Materials.Create("CosmosSky");
            domeMaterial.SetFloat("_Intensity", 0f);
            Add("Milky Way", Meshes.Sphere(96), domeMaterial);

            starMaterial = Materials.Create("CosmosStarfield");
            starMaterial.SetFloat("_Intensity", 1.5f);
            Add("Stars", StarMesh(q.StarCount), starMaterial);

            textures.Enqueue(new MilkyWayJob(q.SkyWidth, 2), job =>
            {
                MilkyWayJob m = (MilkyWayJob)job;
                Texture2D tex = TextureService.Upload(m.Pixels, m.Width, m.Height, false, true, TextureWrapMode.Repeat, TextureWrapMode.Clamp);
                domeMaterial.SetTexture("_MainTex", tex);
                domeMaterial.SetFloat("_Intensity", 0.75f);
                Shader.SetGlobalTexture("_CosmosSky", tex);          // sampled by the black-hole lensing
                Shader.SetGlobalFloat("_CosmosSkyIntensity", 0.75f);
            }, false);
        }

        void Add(string name, Mesh mesh, Material material)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.transform.localScale = Vector3.one * Radius;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        public void Follow(Vector3 cameraPosition) { root.transform.position = cameraPosition; }

        static Mesh StarMesh(int count)
        {
            StarfieldData d = StarfieldData.Generate(count, 1234);
            Vector3[] v = new Vector3[count * 4];
            Color32[] c = new Color32[count * 4];
            Vector2[] uv = new Vector2[count * 4];
            int[] t = new int[count * 6];
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = new Vector3(d.Directions[i * 3], d.Directions[i * 3 + 1], d.Directions[i * 3 + 2]);
                Vector3 right = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.99f ? Vector3.up : Vector3.right).normalized;
                Vector3 up = Vector3.Cross(right, dir);
                float s = d.Radii[i];
                int o = i * 4;
                v[o] = dir + (-right - up) * s;
                v[o + 1] = dir + (right - up) * s;
                v[o + 2] = dir + (right + up) * s;
                v[o + 3] = dir + (-right + up) * s;
                uv[o] = new Vector2(0, 0); uv[o + 1] = new Vector2(1, 0); uv[o + 2] = new Vector2(1, 1); uv[o + 3] = new Vector2(0, 1);
                Color32 col = new Color32(d.Colors[i * 4], d.Colors[i * 4 + 1], d.Colors[i * 4 + 2], d.Colors[i * 4 + 3]);
                c[o] = c[o + 1] = c[o + 2] = c[o + 3] = col;
                int k = i * 6;
                t[k] = o; t[k + 1] = o + 1; t[k + 2] = o + 2;
                t[k + 3] = o; t[k + 4] = o + 2; t[k + 5] = o + 3;
            }
            Mesh m = new Mesh { name = "Starfield", indexFormat = IndexFormat.UInt32 };
            m.vertices = v;
            m.colors32 = c;
            m.uv = uv;
            m.triangles = t;
            return m;
        }
    }
}
