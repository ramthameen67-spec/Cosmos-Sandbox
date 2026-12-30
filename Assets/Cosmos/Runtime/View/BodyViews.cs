using System;
using System.Collections.Generic;
using Cosmos.Procedural;
using Cosmos.Simulation;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Cosmos.Runtime
{
    public sealed class BodyView
    {
        public int Id;
        public GameObject Root;
        public Transform Tilt, Spin, Atmo, Ring, Glow, Flare;
        public MeshFilter Filter;
        public MeshRenderer Sphere, AtmoRenderer, RingRenderer;
        public Material SphereMat, AtmoMat, RingMat, GlowMat, FlareMat;
        public Texture2D Albedo, Data, OverrideAlbedo;
        public Mesh RingMesh;
        public Transform Lens;
        public Material LensMat;
        public float DiskTime;
        public string Key;
        public float SpinDegrees, CloudPhase;
        public bool Disposed;

        // per frame
        public Vector3 ViewPos;
        public float TrueRadius, Radius, Depth, PixelRadius;
        public Vector2 ScreenPos;
        public bool OnScreen;
    }

    /// <summary>Creates and updates the rendering of every body: surfaces, atmospheres, rings, coronae, flares and star lighting.</summary>
    public sealed class BodyViews : IDisposable
    {
        const float ShellRatio = 1.06f;

        readonly TextureService textures;
        readonly QualityProfile quality;
        readonly Transform root;
        readonly Dictionary<int, BodyView> views = new Dictionary<int, BodyView>();
        readonly Mesh[] lods;
        readonly Mesh[] rocks;
        readonly Mesh quad;
        readonly Texture2D ringTex, glowTex, flareTex;

        readonly Vector4[] starPos = new Vector4[4];
        readonly Vector4[] starCol = new Vector4[4];
        readonly Vector4[] occluders = new Vector4[8];
        readonly List<CelestialBody> stars = new List<CelestialBody>();
        readonly List<KeyValuePair<double, CelestialBody>> sorted = new List<KeyValuePair<double, CelestialBody>>();

        public BodyViews(TextureService textureService, QualityProfile q)
        {
            textures = textureService;
            quality = q;
            root = new GameObject("Cosmos Bodies").transform;
            lods = new[] { Meshes.Sphere(24), Meshes.Sphere(48), Meshes.Sphere(q.SphereSegments) };
            rocks = new[] { Meshes.Rock(11), Meshes.Rock(23), Meshes.Rock(37) };
            quad = Meshes.Quad();
            ringTex = TextureService.Upload(EffectTextures.RingProfile(1024, 4, 5), 1024, 4, false, true, TextureWrapMode.Clamp, TextureWrapMode.Clamp);
            glowTex = TextureService.Upload(EffectTextures.Glow(256), 256, 256, true, true, TextureWrapMode.Clamp, TextureWrapMode.Clamp);
            flareTex = TextureService.Upload(EffectTextures.Flare(512), 512, 512, true, true, TextureWrapMode.Clamp, TextureWrapMode.Clamp);
        }

        public BodyView Get(int id) { BodyView v; return views.TryGetValue(id, out v) ? v : null; }
        public IEnumerable<BodyView> All { get { return views.Values; } }

        // ------------------------------------------------------------------ creation

        public static string AppearanceKey(CelestialBody b)
        {
            string k = (int)b.Kind + "|" + (int)b.Class + "|" + b.AppearanceVariant + "|" + b.AppearanceSeed + "|" +
                       (b.NightLights > 0f) + "|" + b.CloudCover.ToString("F2") + "|" + b.TextureKey + "|" + b.RingInner + "-" + b.RingOuter;
            if (b.IsStar) k += "|" + Mathf.RoundToInt((float)(b.Temperature / 200.0));
            return k;
        }

        public void Sync(SimulationWorld world)
        {
            List<int> dead = null;
            foreach (KeyValuePair<int, BodyView> kv in views)
                if (world.Get(kv.Key) == null) { if (dead == null) dead = new List<int>(); dead.Add(kv.Key); }
            if (dead != null)
                for (int i = 0; i < dead.Count; i++) { DestroyView(views[dead[i]]); views.Remove(dead[i]); }

            for (int i = 0; i < world.Bodies.Count; i++)
            {
                CelestialBody b = world.Bodies[i];
                BodyView v;
                if (!views.TryGetValue(b.Id, out v)) { v = Create(b); views[b.Id] = v; }
                string key = AppearanceKey(b);
                if (v.Key != key) Rebuild(v, b, key);
                if (v.Root.name != b.Name) v.Root.name = b.Name;
            }
        }

        static Transform Child(Transform parent, string name)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        static MeshRenderer AddRenderer(Transform t, Mesh mesh, Material mat)
        {
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        BodyView Create(CelestialBody b)
        {
            BodyView v = new BodyView { Id = b.Id, SpinDegrees = (float)(b.SpinPhase * PhysicalConstants.RadToDeg) };
            v.Root = new GameObject(b.Name);
            v.Root.transform.SetParent(root, false);
            v.Tilt = Child(v.Root.transform, "Tilt");
            v.Spin = Child(v.Tilt, "Surface");
            v.Sphere = AddRenderer(v.Spin, lods[1], null);
            v.Filter = v.Spin.GetComponent<MeshFilter>();
            return v;
        }

        void Rebuild(BodyView v, CelestialBody b, string key)
        {
            v.Key = key;
            DestroyExtras(v);
            if (v.SphereMat != null) Object.Destroy(v.SphereMat);
            // Appearance edits rebuild the material and regenerate the surface. Release the
            // previous generated maps here as well as during full disposal, otherwise repeated
            // "New surface" / "Change style" edits leak two GPU textures per edit.
            if (v.Albedo != null) Object.Destroy(v.Albedo);
            if (v.Data != null) Object.Destroy(v.Data);
            v.Albedo = null;
            v.Data = null;
            v.SphereMat = Materials.Create(b.IsStar ? "CosmosStar" : "CosmosPlanet");
            v.Sphere.sharedMaterial = v.SphereMat;
            v.OverrideAlbedo = null;

            if (b.Kind == BodyKind.BlackHole)
            {
                v.Sphere.enabled = false;
                v.LensMat = Materials.Create("CosmosBlackHole");
                v.Lens = Child(v.Root.transform, "Lens");
                AddRenderer(v.Lens, lods[1], v.LensMat);
                return;
            }
            v.Sphere.enabled = true;

            // placeholder colour until the generated surface arrives
            Color ph = b.IsStar ? ToColor(StarColors.Display(b.Temperature)) : PlaceholderColor(b);
            v.SphereMat.SetColor("_Tint", ph);
            v.SphereMat.SetTexture("_MainTex", Texture2D.whiteTexture);
            if (!b.IsStar) v.SphereMat.SetTexture("_DataTex", Texture2D.blackTexture);

            SurfaceRequest req = Request(b, 256);
            // Spend texture memory where it is visible: major planets get the selected
            // quality, while moons/dwarfs use 512px and small bodies use 256px maps.
            // This avoids allocating a full 1K/2K albedo + data pair for every asteroid.
            int full = b.Kind == BodyKind.Planet ? quality.TextureWidth : 512;
            if (b.Kind == BodyKind.Asteroid || b.Kind == BodyKind.Comet) full = 256;
            if (b.IsStar) full = Mathf.Min(quality.TextureWidth, 1024);
            RequestSurface(v, b.Kind, req, full);
            SetupExtras(v, b);
            // Honour optional equirectangular albedo/cloud/night maps. The shipped transparent
            // sphere illustrations are kept for UI thumbnails; they are not valid UV maps.
            ApplyOverrides(v, b);
        }

        public static SurfaceRequest Request(CelestialBody b, int width)
        {
            return new SurfaceRequest
            {
                Class = b.Class, Seed = b.AppearanceSeed, Variant = b.AppearanceVariant, Width = width,
                CloudCover = b.CloudCover, NightLights = b.NightLights > 0f, IsStar = b.IsStar, StarTemperature = b.Temperature
            };
        }

        void RequestSurface(BodyView v, BodyKind kind, SurfaceRequest req, int fullWidth)
        {
            string key = v.Key;
            textures.Enqueue(new SurfaceJob(req), job =>
            {
                if (v.Disposed || v.Key != key) return;
                Assign(v, (SurfaceJob)job);
                if (req.Width < fullWidth)
                {
                    SurfaceRequest hi = new SurfaceRequest
                    {
                        Class = req.Class, Seed = req.Seed, Variant = req.Variant, Width = fullWidth, CloudCover = req.CloudCover,
                        NightLights = req.NightLights, IsStar = req.IsStar, StarTemperature = req.StarTemperature
                    };
                    RequestSurface(v, kind, hi, fullWidth);
                }
            }, req.Width <= 256);
        }

        void Assign(BodyView v, SurfaceJob j)
        {
            Texture2D a = TextureService.Upload(j.Albedo, j.Width, j.Height, false, true, TextureWrapMode.Repeat, TextureWrapMode.Clamp);
            Texture2D d = TextureService.Upload(j.Data, j.Width, j.Height, true, true, TextureWrapMode.Repeat, TextureWrapMode.Clamp);
            if (v.Albedo != null) Object.Destroy(v.Albedo);
            if (v.Data != null) Object.Destroy(v.Data);
            v.Albedo = a;
            v.Data = d;
            v.SphereMat.SetColor("_Tint", Color.white);
            if (v.OverrideAlbedo == null) v.SphereMat.SetTexture("_MainTex", a);
            else v.SphereMat.SetTexture("_MainTex", v.OverrideAlbedo);
            if (!j.Request.IsStar) v.SphereMat.SetTexture("_DataTex", d);
        }

        /// <summary>Optional real maps (e.g. public-domain NASA imagery) from Resources/PlanetTextures.</summary>
        static void ApplyOverrides(BodyView v, CelestialBody b)
        {
            string p = "PlanetTextures/" + b.TextureKey;
            v.OverrideAlbedo = Resources.Load<Texture2D>(p + "_albedo");
            Texture2D clouds = Resources.Load<Texture2D>(p + "_clouds");
            Texture2D night = Resources.Load<Texture2D>(p + "_night");
            if (v.OverrideAlbedo != null)
            {
                v.SphereMat.SetTexture("_MainTex", v.OverrideAlbedo);
                v.SphereMat.SetColor("_Tint", Color.white);
                v.SphereMat.SetFloat("_HeuristicSpec", 1f);
                v.SphereMat.SetFloat("_FlipAlbedo", 1f);
            }
            if (clouds != null) { v.SphereMat.SetTexture("_CloudTex", clouds); v.SphereMat.SetFloat("_UseCloudTex", 1f); }
            if (night != null) { v.SphereMat.SetTexture("_NightTex", night); v.SphereMat.SetFloat("_UseNightTex", 1f); }
        }

        void SetupExtras(BodyView v, CelestialBody b)
        {
            if (b.IsStar)
            {
                if (Materials.Available("CosmosCorona"))
                {
                    v.GlowMat = Materials.Create("CosmosCorona");
                    v.GlowMat.SetFloat("_Seed", (b.AppearanceSeed % 100) * 0.173f);
                }
                else
                {
                    v.GlowMat = Materials.Create("CosmosGlow");     // older/unsupported GPUs keep the soft glow
                    v.GlowMat.SetTexture("_MainTex", glowTex);
                }
                v.Glow = Child(v.Root.transform, "Corona");
                AddRenderer(v.Glow, quad, v.GlowMat);
                v.FlareMat = Materials.Create("CosmosGlow");
                v.FlareMat.SetTexture("_MainTex", flareTex);
                v.FlareMat.SetFloat("_ZTest", 8f);
                v.Flare = Child(v.Root.transform, "Flare");
                AddRenderer(v.Flare, quad, v.FlareMat);
                return;
            }
            v.AtmoMat = Materials.Create("CosmosAtmosphere");
            v.Atmo = Child(v.Root.transform, "Atmosphere");
            v.AtmoRenderer = AddRenderer(v.Atmo, lods[2], v.AtmoMat);
            if (b.RingOuter > b.RingInner && b.RingInner >= 1f)
            {
                v.RingMesh = Meshes.Annulus(b.RingInner, b.RingOuter, 180);
                v.RingMat = Materials.Create("CosmosRing");
                v.RingMat.SetTexture("_MainTex", ringTex);
                v.Ring = Child(v.Tilt, "Rings");
                v.RingRenderer = AddRenderer(v.Ring, v.RingMesh, v.RingMat);
                v.SphereMat.SetTexture("_RingTex", ringTex);
            }
        }

        static Color ToColor(V3 c) { return new Color((float)c.r, (float)c.g, (float)c.b, 1f); }

        static Color PlaceholderColor(CelestialBody b)
        {
            switch (b.Class)
            {
                case PlanetClass.EarthLike:
                case PlanetClass.Ocean: return new Color(0.12f, 0.25f, 0.45f);
                case PlanetClass.GasGiant: return new Color(0.75f, 0.62f, 0.45f);
                case PlanetClass.IceGiant: return new Color(0.3f, 0.5f, 0.8f);
                case PlanetClass.Desert: return new Color(0.65f, 0.38f, 0.22f);
                case PlanetClass.Lava: return new Color(0.35f, 0.12f, 0.05f);
                default: return new Color(0.45f, 0.44f, 0.43f);
            }
        }

        static float Relief(CelestialBody b)
        {
            if (b.Kind == BodyKind.Asteroid) return 0.05f;
            switch (b.Class)
            {
                case PlanetClass.Rocky: return b.Kind == BodyKind.Moon ? 0.035f : 0.028f;
                case PlanetClass.Desert: return 0.015f;
                case PlanetClass.Frozen: return 0.012f;
                case PlanetClass.Volcanic: return 0.018f;
                case PlanetClass.Lava: return 0.008f;
                case PlanetClass.GasGiant:
                case PlanetClass.IceGiant: return 0f;
                default: return 0.012f;
            }
        }

        public static Vector4 Rayleigh(CelestialBody b)
        {
            float k = 22f * Mathf.Clamp(b.AtmosphereGlow, 0.05f, 1f);
            Rgb c = b.AtmosphereColor;
            return new Vector4(c.r * c.r * k, c.g * c.g * k, c.b * c.b * k, 0f);
        }

        // ------------------------------------------------------------------ per frame

        public void Update(SimulationWorld world, ViewFrame f, Camera cam, double simSeconds, float realDt, bool atmospheres, bool bright)
        {
            UpdateStars(world, f);
            UpdateOccluders(world, f);
            Shader.SetGlobalVector("_CosmosSettings", new Vector4(bright ? 0.16f : 0.010f, atmospheres ? 1f : 0f, 2.3f, 0f));

            float nearest = 50f, farthest = 1000f;
            Quaternion facing = cam.transform.rotation;
            for (int i = 0; i < world.Bodies.Count; i++)
            {
                CelestialBody b = world.Bodies[i];
                BodyView v = Get(b.Id);
                if (v == null) continue;

                v.ViewPos = f.Place(b.Position, b.Radius, out v.TrueRadius);
                v.Depth = f.Depth(v.ViewPos);
                float px = f.PixelSize(Mathf.Max(v.Depth, 0.01f));
                float minPx = b.IsStar ? 3.2f : (b.Kind == BodyKind.Planet ? 2.6f : (b.Kind == BodyKind.Moon ? 1.8f : 1.5f));
                v.Radius = Mathf.Max(v.TrueRadius, minPx * px);
                v.PixelRadius = v.Radius / px;
                Vector3 sp = cam.WorldToScreenPoint(v.ViewPos);
                v.ScreenPos = sp;
                float margin = v.PixelRadius + 40f;
                v.OnScreen = v.Depth > 0f && sp.x > -margin && sp.x < Screen.width + margin && sp.y > -margin && sp.y < Screen.height + margin;

                v.Root.transform.localPosition = v.ViewPos;
                v.Tilt.localRotation = Quaternion.Euler(0f, 0f, (float)b.AxialTiltDegrees);
                if (b.RotationPeriod != 0.0 && simSeconds > 0.0)
                {
                    double step = 360.0 / b.RotationPeriod * simSeconds;
                    double cap = 360.0 * realDt;                      // visual cap: at most one turn per second
                    if (Math.Abs(step) > cap) step = Math.Sign(step) * cap;
                    v.SpinDegrees = Mathf.Repeat(v.SpinDegrees - (float)step, 360f);
                }
                v.Spin.localRotation = Quaternion.Euler(0f, v.SpinDegrees, 0f);
                v.Spin.localScale = Vector3.one * v.Radius;
                if (b.Kind == BodyKind.BlackHole)
                {
                    UpdateBlackHoleView(v, f, px, simSeconds > 0.0 ? realDt : 0f);
                    if (v.OnScreen) nearest = Mathf.Min(nearest, Mathf.Max(Vector3.Distance(f.CameraPosition, v.ViewPos) - v.Radius, 0.002f));
                    farthest = Mathf.Max(farthest, v.ViewPos.magnitude * 1.3f + v.Radius * 12f);
                    continue;
                }

                if (b.Kind == BodyKind.Asteroid || b.Kind == BodyKind.Comet)
                    v.Filter.sharedMesh = rocks[(int)((uint)b.AppearanceSeed % (uint)rocks.Length)];
                else v.Filter.sharedMesh = v.PixelRadius < 14f ? lods[0] : (v.PixelRadius < 70f ? lods[1] : lods[2]);

                if (v.OnScreen)
                {
                    float surfaceDist = Vector3.Distance(f.CameraPosition, v.ViewPos) - v.Radius * (v.Ring != null ? b.RingOuter : ShellRatio);
                    nearest = Mathf.Min(nearest, Mathf.Max(surfaceDist, 0.002f));
                }
                farthest = Mathf.Max(farthest, v.ViewPos.magnitude * 1.3f + v.Radius * 4f);

                if (b.IsStar) UpdateStarView(v, b, f, facing, px);
                else UpdatePlanetView(world, v, b, f, atmospheres, simSeconds > 0.0 ? realDt : 0f);
            }
            cam.nearClipPlane = Mathf.Clamp(nearest * 0.5f, 0.001f, 1f);
            cam.farClipPlane = Mathf.Min(farthest, 4e5f);
        }

        Vector4 Flux(CelestialBody b)
        {
            Vector4 flux = Vector4.zero;
            for (int k = 0; k < stars.Count && k < 4; k++)
            {
                double d2 = (stars[k].Position - b.Position).SqrMagnitude;
                if (d2 <= 0.0) continue;
                double f = stars[k].Luminosity / (4.0 * Math.PI * d2) / PhysicalConstants.SolarConstantAtEarth;
                flux[k] = (float)Math.Min(f, 1e12);
            }
            return flux;
        }

        void UpdateStarView(BodyView v, CelestialBody b, ViewFrame f, Quaternion facing, float px)
        {
            V3 c = StarColors.Display(b.Temperature);
            v.SphereMat.SetFloat("_Intensity", 1.45f);
            float glowSize = Mathf.Max(v.Radius * 7f, 40f * px);
            v.Glow.position = v.ViewPos;
            v.Glow.rotation = facing;
            v.Glow.localScale = Vector3.one * glowSize;
            v.GlowMat.SetColor("_Color", new Color((float)c.r, (float)c.g * 0.93f, (float)c.b * 0.85f, 0.85f));
            v.GlowMat.SetFloat("_Radius", 2f * v.Radius / glowSize);

            float visible = v.Depth > 0f ? Occlusion(v, f) : 0f;
            float strength = Mathf.Clamp01(v.PixelRadius / 6f) * 0.35f + 0.55f;
            float flarePx = Mathf.Clamp(220f + v.PixelRadius * 3f, 220f, 620f) * Screen.height / 1080f;
            v.Flare.position = v.ViewPos;
            v.Flare.rotation = facing;
            v.Flare.localScale = Vector3.one * (flarePx * px);
            V3 l = StarColors.Blackbody(b.Temperature);
            v.FlareMat.SetColor("_Color", new Color((float)l.r, (float)l.g, (float)l.b, strength * visible * (v.PixelRadius > 80f ? 0.25f : 0.8f)));
        }

        void UpdateBlackHoleView(BodyView v, ViewFrame f, float px, float dt)
        {
            float rs = Mathf.Max(v.TrueRadius, 0.6f * px);       // keep a small, visible disk when far away
            v.Radius = rs * 2.6f;                                 // the shadow: what you can click
            v.PixelRadius = v.Radius / px;
            v.DiskTime += dt * 0.6f;
            v.Lens.position = v.ViewPos;
            v.Lens.localScale = Vector3.one * (rs * 25f);
            v.LensMat.SetFloat("_Rs", rs);
            v.LensMat.SetFloat("_Steps", quality.TextureWidth >= 1024 ? 180f : 110f);
            v.LensMat.SetFloat("_DiskTime", v.DiskTime);
            v.LensMat.SetVector("_DiskNormal", v.Tilt.up);
        }

        float Occlusion(BodyView star, ViewFrame f)
        {
            Vector3 cam = f.CameraPosition;
            Vector3 dir = star.ViewPos - cam;
            float dist = dir.magnitude;
            if (dist <= 0f) return 1f;
            dir /= dist;
            float vis = 1f;
            foreach (BodyView o in views.Values)
            {
                if (o == star) continue;
                Vector3 oc = o.ViewPos - cam;
                float t = Vector3.Dot(oc, dir);
                if (t <= 0f || t >= dist) continue;
                float miss = (oc - dir * t).magnitude;
                float r = o.TrueRadius;
                vis *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(r * 0.92f, r * 1.12f, miss));
            }
            return vis;
        }

        void UpdatePlanetView(SimulationWorld world, BodyView v, CelestialBody b, ViewFrame f, bool atmospheres, float cloudDt)
        {
            Material m = v.SphereMat;
            bool inflated = v.TrueRadius < v.Radius * 0.99f;
            Vector4 flux = Flux(b);
            v.CloudPhase = Mathf.Repeat(v.CloudPhase + cloudDt * 0.0012f, 1f);
            float atmo = atmospheres && !inflated ? Mathf.Clamp01(b.AtmosphereGlow) : 0f;
            bool oceanic = b.Class == PlanetClass.EarthLike || b.Class == PlanetClass.Ocean || b.Class == PlanetClass.SuperEarth;
            float emissive = b.Class == PlanetClass.Lava ? 1.4f : (b.Class == PlanetClass.Volcanic && b.AppearanceVariant % 2 == 0 ? 1.1f : 0f);

            m.SetVector("_StarFlux", flux);
            m.SetFloat("_PlanetRadius", v.Radius);
            m.SetFloat("_BumpScale", inflated ? 0f : Relief(b) * v.Radius);
            m.SetFloat("_DetailAmount", Mathf.Clamp01((v.PixelRadius - 180f) / 500f) * quality.Detail);
            m.SetFloat("_CloudShift", v.CloudPhase);
            m.SetFloat("_CloudStrength", Mathf.Clamp01(b.CloudOpacity));
            m.SetFloat("_AtmoStrength", atmo);
            m.SetVector("_BetaR", Rayleigh(b));
            m.SetFloat("_Specular", oceanic ? 0.9f : (b.Class == PlanetClass.Frozen ? 0.15f : 0f));
            m.SetFloat("_NightLights", b.NightLights);
            m.SetFloat("_Emissive", emissive);

            bool rings = v.Ring != null;
            m.SetFloat("_RingOpacity", rings && !inflated ? b.RingOpacity : 0f);
            if (rings)
            {
                m.SetFloat("_RingInner", b.RingInner);
                m.SetFloat("_RingOuter", b.RingOuter);
                m.SetVector("_RingNormal", v.Tilt.up);
                v.Ring.localScale = Vector3.one * v.Radius;
                v.RingMat.SetFloat("_PlanetRadius", v.Radius);
                v.RingMat.SetFloat("_Opacity", b.RingOpacity);
                v.RingMat.SetVector("_StarFlux", flux);
                v.RingRenderer.enabled = !inflated;
            }

            if (v.AtmoRenderer != null)
            {
                bool show = atmo > 0.02f && v.PixelRadius > 3f;
                v.AtmoRenderer.enabled = show;
                if (show)
                {
                    v.Atmo.localScale = Vector3.one * (v.Radius * ShellRatio);
                    Material a = v.AtmoMat;
                    a.SetVector("_StarFlux", flux);
                    a.SetVector("_BetaR", Rayleigh(b));
                    a.SetFloat("_Mie", 1.1f * atmo);
                    a.SetFloat("_Strength", 0.42f);
                    a.SetFloat("_ShellRatio", ShellRatio);
                    a.SetFloat("_PlanetRadius", v.Radius);
                    bool inside = Vector3.Distance(f.CameraPosition, v.ViewPos) < v.Radius * (ShellRatio + 0.01f);
                    a.SetFloat("_Cull", inside ? 1f : 2f);
                    a.SetFloat("_ZTest", inside ? 8f : 4f);
                }
            }
        }

        void UpdateStars(SimulationWorld world, ViewFrame f)
        {
            sorted.Clear();
            for (int i = 0; i < world.Bodies.Count; i++)
            {
                CelestialBody b = world.Bodies[i];
                if (b.Luminosity <= 0.0) continue;
                double d2 = Math.Max((b.Position - f.Origin).SqrMagnitude, b.Radius * b.Radius);
                sorted.Add(new KeyValuePair<double, CelestialBody>(-b.Luminosity / d2, b));
            }
            sorted.Sort((x, y) => x.Key.CompareTo(y.Key));
            stars.Clear();
            for (int i = 0; i < sorted.Count && i < 4; i++) stars.Add(sorted[i].Value);
            for (int i = 0; i < 4; i++)
            {
                if (i < stars.Count)
                {
                    float r;
                    Vector3 p = f.Place(stars[i].Position, stars[i].Radius, out r);
                    V3 c = M.Mix(StarColors.Blackbody(stars[i].Temperature), new V3(1, 1, 1), 0.45);
                    starPos[i] = new Vector4(p.x, p.y, p.z, r);
                    starCol[i] = new Vector4((float)c.r, (float)c.g, (float)c.b, 1f);
                }
                else { starPos[i] = Vector4.zero; starCol[i] = Vector4.zero; }
            }
            Shader.SetGlobalVectorArray("_CosmosStarPos", starPos);
            Shader.SetGlobalVectorArray("_CosmosStarCol", starCol);
            Shader.SetGlobalFloat("_CosmosStarCount", stars.Count);
        }

        void UpdateOccluders(SimulationWorld world, ViewFrame f)
        {
            sorted.Clear();
            for (int i = 0; i < world.Bodies.Count; i++)
            {
                CelestialBody b = world.Bodies[i];
                if (b.IsStar) continue;
                sorted.Add(new KeyValuePair<double, CelestialBody>((b.Position - f.Origin).Magnitude - b.Radius, b));
            }
            sorted.Sort((x, y) => x.Key.CompareTo(y.Key));
            int count = Math.Min(sorted.Count, 8);
            for (int i = 0; i < 8; i++)
            {
                if (i < count)
                {
                    float r;
                    Vector3 p = f.Place(sorted[i].Value.Position, sorted[i].Value.Radius, out r);
                    occluders[i] = new Vector4(p.x, p.y, p.z, r);
                }
                else occluders[i] = Vector4.zero;
            }
            Shader.SetGlobalVectorArray("_CosmosOcc", occluders);
            Shader.SetGlobalFloat("_CosmosOccCount", count);
        }

        /// <summary>Screen-space picking with a minimum touch target.</summary>
        public int Pick(Vector2 screen, float slopPixels)
        {
            int best = -1;
            float bestScore = float.MaxValue;
            foreach (BodyView v in views.Values)
            {
                if (!v.OnScreen) continue;
                float d = Vector2.Distance(screen, v.ScreenPos);
                if (d > Mathf.Max(v.PixelRadius, slopPixels)) continue;
                float score = d <= v.PixelRadius ? -1e7f + v.Depth : d;
                if (score < bestScore) { bestScore = score; best = v.Id; }
            }
            return best;
        }

        void DestroyExtras(BodyView v)
        {
            if (v.Atmo != null) Object.Destroy(v.Atmo.gameObject);
            if (v.Ring != null) Object.Destroy(v.Ring.gameObject);
            if (v.Glow != null) Object.Destroy(v.Glow.gameObject);
            if (v.Flare != null) Object.Destroy(v.Flare.gameObject);
            if (v.Lens != null) Object.Destroy(v.Lens.gameObject);
            if (v.LensMat != null) Object.Destroy(v.LensMat);
            v.Lens = null;
            v.LensMat = null;
            if (v.RingMesh != null) Object.Destroy(v.RingMesh);
            if (v.AtmoMat != null) Object.Destroy(v.AtmoMat);
            if (v.RingMat != null) Object.Destroy(v.RingMat);
            if (v.GlowMat != null) Object.Destroy(v.GlowMat);
            if (v.FlareMat != null) Object.Destroy(v.FlareMat);
            v.Atmo = v.Ring = v.Glow = v.Flare = null;
            v.AtmoRenderer = null;
            v.RingRenderer = null;
            v.RingMesh = null;
            v.AtmoMat = v.RingMat = v.GlowMat = v.FlareMat = null;
        }

        void DestroyView(BodyView v)
        {
            v.Disposed = true;
            DestroyExtras(v);
            if (v.SphereMat != null) Object.Destroy(v.SphereMat);
            if (v.Albedo != null) Object.Destroy(v.Albedo);
            if (v.Data != null) Object.Destroy(v.Data);
            Object.Destroy(v.Root);
        }

        public void Dispose()
        {
            foreach (BodyView v in views.Values) DestroyView(v);
            views.Clear();
            if (root != null) Object.Destroy(root.gameObject);
            for (int i = 0; i < lods.Length; i++) Object.Destroy(lods[i]);
            for (int i = 0; i < rocks.Length; i++) Object.Destroy(rocks[i]);
            Object.Destroy(quad);
            Object.Destroy(ringTex);
            Object.Destroy(glowTex);
            Object.Destroy(flareTex);
        }
    }
}
