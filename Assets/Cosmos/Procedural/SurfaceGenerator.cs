using System;
using System.Diagnostics;
using Cosmos.Simulation;

namespace Cosmos.Procedural
{
    public sealed class SurfaceRequest
    {
        public PlanetClass Class = PlanetClass.Rocky;
        public int Seed = 1;
        public int Variant = 0;
        public int Width = 512;               // equirectangular, height = Width / 2
        public double CloudCover = -1.0;      // negative = class default
        public bool NightLights = false;
        public bool IsStar = false;
        public double StarTemperature = 5772.0;
    }

    /// <summary>
    /// Generates an equirectangular surface set. Albedo = RGBA (colour, sRGB-style). Data = RGBA (height, ocean-specular mask,
    /// city lights, cloud coverage), to be sampled as LINEAR data. Pure C#: run it on a worker thread with Run(), or time-slice
    /// it on the main thread with Step(budgetMs) (WebGL has no threads). The algorithms were look-developed with tools/procedural_preview.py.
    /// </summary>
    public sealed class SurfaceJob : IGenerationJob
    {
        struct Px { public V3 Alb; public double Height, Spec, Lights, Cloud; }

        public readonly SurfaceRequest Request;
        public readonly int Width;
        public readonly int Height;
        public readonly byte[] Albedo;
        public readonly byte[] Data;
        volatile bool done;
        volatile bool failed;
        public bool Done { get { return done; } }
        public bool Failed { get { return failed; } }

        readonly Noise3D n;
        readonly double[] cosLon;
        readonly double[] sinLon;
        readonly V3 starColor;
        readonly double cloudCover;
        int nextRow;

        const double SeaEarth = 0.529;   // 70th percentile of the base height field (measured with the preview tool)
        const double SeaOcean = 0.612;   // 95th percentile

        static readonly V3 CSavanna = new V3(0.50, 0.45, 0.20), CDesert = new V3(0.76, 0.63, 0.40), CTundra = new V3(0.46, 0.49, 0.42);
        static readonly V3 CRock = new V3(0.40, 0.35, 0.30), CSnow = new V3(0.95, 0.96, 0.98), CIce = new V3(0.92, 0.95, 0.98);
        static readonly V3 CGrass = new V3(0.20, 0.33, 0.11), CForest = new V3(0.07, 0.20, 0.08);
        static readonly V3 COceanShallow = new V3(0.04, 0.28, 0.45), COceanDeep = new V3(0.01, 0.04, 0.15), COceanCoast = new V3(0.12, 0.50, 0.55);
        static readonly V3 CWhite = new V3(1.0, 1.0, 1.0);

        static readonly V3[][] GasPalettes = new V3[][]
        {
            new V3[] { new V3(0.93, 0.89, 0.80), new V3(0.80, 0.55, 0.34), new V3(0.53, 0.36, 0.26), new V3(0.90, 0.78, 0.62), new V3(0.70, 0.45, 0.30) },
            new V3[] { new V3(0.90, 0.84, 0.64), new V3(0.80, 0.70, 0.48), new V3(0.68, 0.58, 0.40), new V3(0.93, 0.89, 0.72), new V3(0.76, 0.66, 0.46) },
            new V3[] { new V3(0.70, 0.64, 0.58), new V3(0.46, 0.38, 0.32), new V3(0.30, 0.25, 0.22), new V3(0.78, 0.72, 0.64), new V3(0.40, 0.33, 0.28) },
        };

        static readonly double[] CraterFreq = { 3.0, 7.0, 16.0, 36.0 };
        static readonly double[] CraterAmp = { 1.0, 0.8, 0.6, 0.45 };

        public SurfaceJob(SurfaceRequest request)
        {
            Request = request;
            Width = Math.Max(16, request.Width);
            Height = Math.Max(8, Width / 2);
            Albedo = new byte[Width * Height * 4];
            Data = new byte[Width * Height * 4];
            n = new Noise3D(request.Seed * 7919 + 13);
            cosLon = new double[Width];
            sinLon = new double[Width];
            for (int x = 0; x < Width; x++)
            {
                double lon = (x + 0.5) / Width * 2.0 * Math.PI;
                cosLon[x] = Math.Cos(lon);
                sinLon[x] = Math.Sin(lon);
            }
            starColor = StarColors.Display(request.StarTemperature);
            cloudCover = request.CloudCover >= 0.0 ? request.CloudCover : DefaultCloudCover(request.Class, request.Variant);
        }

        public static double DefaultCloudCover(PlanetClass c, int variant)
        {
            switch (c)
            {
                case PlanetClass.EarthLike: return 0.45;
                case PlanetClass.Ocean: return 0.60;
                case PlanetClass.SuperEarth: return 0.50;
                case PlanetClass.Desert: return variant == 0 ? 0.08 : (variant == 2 ? 0.05 : 0.0);
                case PlanetClass.Volcanic: return 0.12;
                case PlanetClass.Lava: return 0.10;
                default: return 0.0;
            }
        }

        public float Progress { get { return done ? 1f : (float)nextRow / Height; } }

        /// <summary>Runs to completion (intended for a worker thread). Never throws; sets Failed instead.</summary>
        public void Run()
        {
            try { Step(double.PositiveInfinity); }
            catch (Exception) { failed = true; done = true; }
        }

        /// <summary>Processes rows until the time budget is used up. Returns true when finished.</summary>
        public bool Step(double budgetMilliseconds)
        {
            if (done) return true;
            Stopwatch sw = Stopwatch.StartNew();
            while (nextRow < Height)
            {
                ShadeRow(nextRow);
                nextRow++;
                if (sw.Elapsed.TotalMilliseconds > budgetMilliseconds) break;
            }
            if (nextRow >= Height) done = true;
            return done;
        }

        void ShadeRow(int y)
        {
            double lat = (0.5 - (y + 0.5) / Height) * Math.PI;
            double cl = Math.Cos(lat), sl = Math.Sin(lat);
            for (int x = 0; x < Width; x++)
            {
                double X = cl * cosLon[x], Y = sl, Z = cl * sinLon[x];
                Px o = new Px();
                Generate(X, Y, Z, ref o);
                int i = (y * Width + x) * 4;
                Albedo[i] = M.ToByte(o.Alb.r); Albedo[i + 1] = M.ToByte(o.Alb.g); Albedo[i + 2] = M.ToByte(o.Alb.b); Albedo[i + 3] = 255;
                Data[i] = M.ToByte(o.Height); Data[i + 1] = M.ToByte(o.Spec); Data[i + 2] = M.ToByte(o.Lights); Data[i + 3] = M.ToByte(o.Cloud);
            }
        }

        void Generate(double X, double Y, double Z, ref Px o)
        {
            if (Request.IsStar) { GenStar(X, Y, Z, ref o); return; }
            int v = Request.Variant < 0 ? 0 : Request.Variant;
            switch (Request.Class)
            {
                case PlanetClass.EarthLike: GenEarth(X, Y, Z, SeaEarth, CGrass, CForest, ref o); break;
                case PlanetClass.Ocean: GenEarth(X, Y, Z, SeaOcean, CGrass, CForest, ref o); break;
                case PlanetClass.SuperEarth:
                    if (v % 3 == 1) GenEarth(X, Y, Z, SeaEarth, new V3(0.10, 0.40, 0.36), new V3(0.04, 0.17, 0.16), ref o);
                    else if (v % 3 == 2) GenEarth(X, Y, Z, SeaEarth, new V3(0.55, 0.36, 0.16), new V3(0.30, 0.18, 0.09), ref o);
                    else GenEarth(X, Y, Z, SeaEarth, CGrass, CForest, ref o);
                    break;
                case PlanetClass.Desert: GenDesert(X, Y, Z, v % 3, ref o); break;
                case PlanetClass.Frozen: GenFrozen(X, Y, Z, v % 3, ref o); break;
                case PlanetClass.Volcanic: GenVolcanic(X, Y, Z, v % 2, ref o); break;
                case PlanetClass.Lava: GenLava(X, Y, Z, ref o); break;
                case PlanetClass.GasGiant: GenGas(X, Y, Z, v % 3, ref o); break;
                case PlanetClass.IceGiant: GenIce(X, Y, Z, v % 3, ref o); break;
                default: GenRocky(X, Y, Z, v % 3, ref o); break;
            }
            if (!Request.IsStar && cloudCover > 0.02 && Request.Class != PlanetClass.GasGiant && Request.Class != PlanetClass.IceGiant)
                o.Cloud = Clouds(X, Y, Z, cloudCover);
        }

        // ------------------------------------------------------------------ shared pieces

        double Clouds(double X, double Y, double Z, double cover)
        {
            double cw = n.Fbm(X * 2.2 + 40, Y * 2.2, Z * 2.2, 4);
            double cl = 0.5 + 0.5 * n.Fbm((X + 0.5 * cw) * 2.6, (Y * 1.6 + 0.25 * cw) * 2.6, (Z + 0.5 * cw) * 2.6, 7);
            double band = 0.80 + 0.20 * Math.Cos(Math.Abs(Y) * Math.PI * 2.2);
            double thr = 0.462 + (0.55 - cover) * 0.08;
            double fine = 0.5 + 0.5 * n.Fbm(X * 14, Y * 14, Z * 14, 4);
            double c = M.Smooth(thr - 0.045, thr + 0.07, cl * band) * (0.62 + 0.55 * fine);
            return Math.Min(c, 0.88);
        }

        void Craters(double X, double Y, double Z, double strength, out double dh, out double da)
        {
            dh = 0.0; da = 0.0;
            for (int i = 0; i < 4; i++)
            {
                double f1, f2, hid;
                n.Cell(X * CraterFreq[i] + 13.0, Y * CraterFreq[i] + 7.0, Z * CraterFreq[i] + 3.0, out f1, out f2, out hid);
                if (hid <= 0.35) continue;
                double rad = 0.16 + 0.26 * (hid - 0.35) / 0.65;
                double rho = f1 / rad;
                double bowl = 1.0 - M.Smooth(0.0, 1.0, rho);
                double rim = Math.Exp(-Sq((rho - 1.0) / 0.13));
                double halo = Math.Exp(-Sq((rho - 1.6) / 0.45));
                dh += CraterAmp[i] * (-0.8 * bowl + 0.55 * rim) * strength;
                da += CraterAmp[i] * (-0.20 * bowl + 0.24 * rim + 0.07 * halo) * strength;
            }
        }

        static double Sq(double x) { return x * x; }

        // ------------------------------------------------------------------ terrestrial families

        void GenEarth(double X, double Y, double Z, double sea, V3 grass, V3 forest, ref Px o)
        {
            double wx = n.Fbm(X * 1.6 + 3.3, Y * 1.6, Z * 1.6, 4);
            double wy = n.Fbm(X * 1.6, Y * 1.6 + 5.1, Z * 1.6, 4);
            double wz = n.Fbm(X * 1.6, Y * 1.6, Z * 1.6 + 8.7, 4);
            double qx = X + 0.45 * wx, qy = Y + 0.45 * wy, qz = Z + 0.45 * wz;
            double h = 0.5 + 0.5 * n.Fbm(qx * 1.9, qy * 1.9, qz * 1.9, 7);
            double mt = n.Ridged(qx * 5.0, qy * 5.0, qz * 5.0, 5);
            double land = M.Smooth(sea - 0.004, sea + 0.004, h);
            double elev = M.Clamp01((h - sea) / 0.12);
            double relief = elev * 0.9 + mt * 0.30 * M.Smooth(0.0, 0.18, elev);
            double ay = Math.Abs(Y);
            double temp = 1.0 - Math.Pow(ay, 1.25) + 0.14 * n.Fbm(X * 3 + 9, Y * 3, Z * 3, 3) - 0.30 * elev;
            double moist = n.V01(X * 2.4 + 21, Y * 2.4, Z * 2.4, 5);
            double fo = M.Smooth(0.50, 0.70, moist) * M.Smooth(0.35, 0.70, temp);
            double dry = M.Smooth(0.50, 0.36, moist) * M.Smooth(0.30, 0.55, temp);
            double sv = M.Smooth(0.38, 0.50, moist) * (1.0 - M.Smooth(0.50, 0.62, moist)) * M.Smooth(0.55, 0.8, temp);
            double cold = M.Smooth(0.40, 0.18, temp);
            V3 c = M.Mix(grass, forest, fo);
            c = M.Mix(c, CSavanna, sv * 0.8);
            c = M.Mix(c, CDesert, dry);
            c = M.Mix(c, CTundra, cold);
            c = M.Mix(c, CRock, M.Smooth(0.35, 0.7, relief));
            c = M.Mix(c, CSnow, M.Clamp01(M.Smooth(0.62, 0.85, relief + 0.25 * (0.5 - temp))));
            c = c * (0.88 + 0.28 * n.Fbm(X * 30, Y * 30, Z * 30, 3));

            double depth = M.Clamp01((sea - h) / 0.10);
            V3 oc = M.Mix(COceanShallow, COceanDeep, Math.Pow(M.Smooth(0.0, 1.0, depth), 0.6));
            oc = M.Mix(oc, COceanCoast, (1.0 - M.Smooth(0.0, 0.12, depth)) * 0.55);
            V3 alb = M.Mix(oc, c, land);
            double ice = M.Smooth(0.83, 0.90, ay + 0.04 * n.Fbm(X * 6, Y * 6, Z * 6, 4));
            alb = M.Mix(alb, CIce, ice);

            double lights = 0.0;
            if (Request.NightLights)
            {
                double pop = M.Smooth(0.515, 0.560, 0.5 + 0.5 * n.Fbm(X * 3.0 + 70, Y * 3.0, Z * 3.0, 4));
                double spots = M.Smooth(0.575, 0.620, 0.5 + 0.5 * n.Fbm(X * 48, Y * 48, Z * 48, 3));
                lights = land * pop * spots * (1.0 - M.Smooth(0.72, 0.86, ay)) * (1.0 - ice);
            }
            o.Alb = alb;
            o.Height = 0.3 + 0.7 * land * M.Clamp01(relief);
            o.Spec = (1.0 - land) * (1.0 - ice);
            o.Lights = lights;
        }

        void GenRocky(double X, double Y, double Z, int variant, ref Px o)
        {
            double h = n.V01(X * 2.5, Y * 2.5, Z * 2.5, 7);
            double dh, da;
            Craters(X, Y, Z, 1.0, out dh, out da);
            V3 baseC = variant == 0 ? new V3(0.46, 0.42, 0.38) : (variant == 1 ? new V3(0.55, 0.54, 0.53) : new V3(0.20, 0.19, 0.18));
            V3 alb = baseC * ((0.88 + 0.24 * h) * (1.0 + da));
            if (variant == 1)
            {
                double maria = M.Smooth(0.50, 0.34, n.V01(X * 1.3 + 5, Y * 1.3, Z * 1.3, 4));
                alb = M.Mix(alb, alb * new V3(0.52, 0.53, 0.57), maria);
            }
            o.Alb = alb;
            o.Height = M.Clamp01(0.5 + 0.4 * h + 0.9 * dh);
        }

        void GenDesert(double X, double Y, double Z, int variant, ref Px o)
        {
            if (variant == 1)   // Venus-like thick haze: swirling yellow bands, no relief
            {
                double t = n.Fbm(X * 1.5, Y * 0.8, Z * 1.5, 5);
                double b = 0.5 + 0.5 * Math.Sin(Y * 8 + 3.2 * t) * (0.7 + 0.3 * n.Fbm(X * 4, Y * 2, Z * 4, 3));
                o.Alb = M.Mix(new V3(0.78, 0.60, 0.32), new V3(0.95, 0.88, 0.68), b);
                o.Height = 0.5;
                return;
            }
            if (variant == 2)   // Sahara-like dunes
            {
                double h2 = n.V01(X * 2.2, Y * 2.2, Z * 2.2, 7);
                double dunes = n.Ridged(X * 7, Y * 3.5, Z * 7, 4);
                V3 a2 = M.Mix(new V3(0.74, 0.55, 0.30), new V3(0.90, 0.74, 0.48), M.Clamp01(0.3 * h2 + 0.9 * dunes));
                double rockp = M.Smooth(0.58, 0.72, n.V01(X * 1.8 + 6, Y * 1.8, Z * 1.8, 5));
                o.Alb = M.Mix(a2, new V3(0.36, 0.28, 0.20), rockp * 0.7);
                o.Height = M.Clamp01(0.4 + 0.5 * dunes);
                return;
            }
            double h = n.V01(X * 2.2, Y * 2.2, Z * 2.2, 7);   // Mars-like
            double dh, da;
            Craters(X, Y, Z, 0.5, out dh, out da);
            double dark = M.Smooth(0.50, 0.32, n.V01(X * 1.7 + 11, Y * 1.7, Z * 1.7, 5));
            V3 baseC = M.Mix(new V3(0.60, 0.30, 0.16), new V3(0.76, 0.48, 0.29), 0.25 + 0.5 * h);
            V3 alb = M.Mix(baseC, new V3(0.34, 0.21, 0.15), dark * 0.55) * (1.0 + da);
            double cap = M.Smooth(0.93, 0.97, Math.Abs(Y) + 0.02 * n.Fbm(X * 8, Y * 8, Z * 8, 3));
            o.Alb = M.Mix(alb, new V3(0.93, 0.94, 0.96), cap);
            o.Height = M.Clamp01(0.5 + 0.5 * h + 0.7 * dh);
        }

        void GenFrozen(double X, double Y, double Z, int variant, ref Px o)
        {
            double h = n.V01(X * 2.4, Y * 2.4, Z * 2.4, 6);
            double dh, da;
            Craters(X, Y, Z, 0.35, out dh, out da);
            V3 alb;
            if (variant == 1)   // Pluto-like: tan/pink with dark patches and a bright plain
            {
                alb = new V3(0.72, 0.60, 0.50) * (0.85 + 0.30 * h);
                double dark = M.Smooth(0.42, 0.30, n.V01(X * 1.6 + 9, Y * 1.6, Z * 1.6, 5));
                alb = M.Mix(alb, new V3(0.35, 0.22, 0.18), dark * 0.8);
                double plain = M.Smooth(0.66, 0.74, n.V01(X * 1.1 + 31, Y * 1.1, Z * 1.1, 4));
                alb = M.Mix(alb, new V3(0.93, 0.90, 0.86), plain);
            }
            else                // Europa-like (0) / blue glacier (2): bright ice, thin dark fractures
            {
                V3 ice = variant == 2 ? new V3(0.72, 0.84, 0.95) : new V3(0.86, 0.84, 0.78);
                V3 crk = variant == 2 ? new V3(0.35, 0.55, 0.80) : new V3(0.58, 0.36, 0.24);
                alb = ice * (0.90 + 0.20 * h);
                double crack = M.Smooth(0.60, 0.76, n.Ridged(X * 3.4 + 2, Y * 3.4, Z * 3.4, 4));
                alb = M.Mix(alb, crk, crack * 0.70);
            }
            o.Alb = alb * (1.0 + da);
            o.Height = M.Clamp01(0.5 + 0.4 * h + 0.9 * dh);
        }

        void GenVolcanic(double X, double Y, double Z, int variant, ref Px o)
        {
            double h = n.V01(X * 2.4, Y * 2.4, Z * 2.4, 6);
            double dh, da;
            Craters(X, Y, Z, 0.3, out dh, out da);
            V3 a;
            double height;
            if (variant == 1)   // Io-like sulphur world with dark pits
            {
                a = M.Mix(new V3(0.86, 0.78, 0.30), new V3(0.80, 0.42, 0.12), M.Smooth(0.40, 0.62, n.V01(X * 2 + 4, Y * 2, Z * 2, 5)));
                a = M.Mix(a, new V3(0.92, 0.92, 0.85), M.Smooth(0.62, 0.80, n.V01(X * 3.3 + 17, Y * 3.3, Z * 3.3, 4)) * 0.8);
                double f1, f2, hid;
                n.Cell(X * 9 + 1, Y * 9, Z * 9, out f1, out f2, out hid);
                if (hid > 0.6)
                {
                    double pit = 1.0 - M.Smooth(0.05, 0.16, f1);
                    double ring = Math.Exp(-Sq((f1 - 0.24) / 0.05));
                    a = M.Mix(a, new V3(0.62, 0.20, 0.08), ring * 0.7);
                    a = M.Mix(a, new V3(0.08, 0.06, 0.05), pit * 0.95);
                }
                height = 0.5 + 0.2 * h;
            }
            else                // dark basalt crust with thin glowing lava rivers
            {
                a = new V3(0.11, 0.09, 0.09) * (0.7 + 0.6 * h);
                a = M.Mix(a, new V3(0.24, 0.22, 0.22), M.Smooth(0.55, 0.7, n.V01(X * 2 + 8, Y * 2, Z * 2, 5)) * 0.6);
                double lava = M.Smooth(0.64, 0.78, n.Ridged(X * 2.2, Y * 2.2, Z * 2.2, 5));
                double fine = n.V01(X * 12, Y * 12, Z * 12, 3);
                a = M.Mix(a, new V3(1.0, 0.42, 0.08) * (0.8 + 0.4 * fine), lava);
                height = 0.5 + 0.4 * h + 0.9 * dh;
            }
            o.Alb = a * (1.0 + da);
            o.Height = M.Clamp01(height);
        }

        void GenLava(double X, double Y, double Z, ref Px o)
        {
            double f1, f2, hid;
            n.Cell(X * 5 + 2, Y * 5, Z * 5, out f1, out f2, out hid);
            double lane = M.Smooth(0.0, 0.10, f2 - f1);
            V3 crust = new V3(0.06, 0.04, 0.04) * (0.7 + 0.6 * n.V01(X * 8, Y * 8, Z * 8, 4));
            V3 lava = new V3(1.0, 0.45, 0.08) * (0.75 + 0.5 * n.V01(X * 14, Y * 14, Z * 14, 3));
            o.Alb = M.Mix(lava, crust, lane);
            o.Height = 0.4 + 0.4 * lane * n.V01(X * 3, Y * 3, Z * 3, 4);
        }

        // ------------------------------------------------------------------ giants

        static V3 Ramp(V3[] pal, double b)
        {
            double k = M.Clamp01(b) * (pal.Length - 1) * 0.9999;
            int i0 = (int)k;
            double f = k - i0;
            return M.Mix(pal[i0], pal[Math.Min(i0 + 1, pal.Length - 1)], f);
        }

        static void Storm(ref V3 alb, double lat, double lon, double lat0, double lon0, double rw, double rh, V3 col, double k)
        {
            double dx = M.WrapPi(lon - lon0) / rw, dy = (lat - lat0) / rh;
            double d = dx * dx + dy * dy;
            if (d >= 1.0) return;
            double swirl = 0.85 + 0.15 * Math.Sin(8.0 * Math.Sqrt(d) + 6.0 * Math.Atan2(dy, dx));
            alb = M.Mix(alb, col * swirl, M.Smooth(1.0, 0.35, d) * k);
        }

        void GenGas(double X, double Y, double Z, int variant, ref Px o)
        {
            V3[] pal = GasPalettes[variant];
            double t = n.Fbm(X * 2.5, Y * 0.9, Z * 2.5, 5);
            double t2 = n.Fbm(X * 7, Y * 2.2, Z * 7, 4);
            double b = 0.5 + 0.5 * (0.55 * Math.Sin(Y * 11 + 3 * t) + 0.30 * Math.Sin(Y * 24 + 5 * t + 1.3) + 0.15 * Math.Sin(Y * 43 + 7 * t2));
            V3 alb = Ramp(pal, b + 0.10 * t2);
            double lat = Math.Asin(Math.Max(-1.0, Math.Min(1.0, Y)));
            double lon = Math.Atan2(Z, X);
            Storm(ref alb, lat, lon, -0.38, 2.2, 0.50, 0.14, new V3(0.76, 0.34, 0.22), 0.9);
            Storm(ref alb, lat, lon, 0.42, 4.5, 0.20, 0.06, new V3(0.95, 0.93, 0.90), 0.9);
            Storm(ref alb, lat, lon, -0.55, 5.4, 0.16, 0.05, new V3(0.95, 0.93, 0.90), 0.9);
            o.Alb = alb;
            o.Height = 0.5;
        }

        void GenIce(double X, double Y, double Z, int variant, ref Px o)
        {
            V3 baseC = variant == 0 ? new V3(0.55, 0.80, 0.84) : (variant == 1 ? new V3(0.20, 0.36, 0.78) : new V3(0.25, 0.60, 0.62));
            double t = n.Fbm(X * 2.2, Y * 0.8, Z * 2.2, 5);
            double b = 0.5 + 0.5 * Math.Sin(Y * 9 + 2.5 * t);
            V3 alb = baseC * (0.86 + 0.20 * b);
            if (variant == 1)
            {
                double streak = M.Smooth(0.70, 0.90, n.Ridged(X * 1.1, Y * 11.0, Z * 1.1, 4) + 0.2 * t);
                alb = M.Mix(alb, new V3(0.80, 0.90, 1.0), streak * 0.30);
                double lat = Math.Asin(Math.Max(-1.0, Math.Min(1.0, Y)));
                double lon = Math.Atan2(Z, X);
                double d = Sq(M.WrapPi(lon - 1.0) / 0.38) + Sq((lat + 0.35) / 0.14);
                alb = M.Mix(alb, new V3(0.08, 0.14, 0.38), M.Smooth(1.0, 0.3, d) * 0.8);
            }
            o.Alb = alb;
            o.Height = 0.5;
        }

        // ------------------------------------------------------------------ stars

        void GenStar(double X, double Y, double Z, ref Px o)
        {
            double f1, f2, hid;
            n.Cell(X * 38 + 3, Y * 38 + 3, Z * 38 + 3, out f1, out f2, out hid);
            double lane = M.Smooth(0.0, 0.22, f2 - f1);
            double g = 0.62 + 0.38 * lane * (1.0 - 0.35 * f1) + 0.10 * n.Fbm(X * 6, Y * 6, Z * 6, 4) + 0.06 * (hid - 0.5);
            double spots = M.Smooth(0.88, 0.96, n.V01(X * 7 + 50, Y * 7, Z * 7, 4)) * M.Smooth(0.55, 0.30, Math.Abs(Y));
            g *= 1.0 - 0.55 * spots;
            V3 dark = starColor * new V3(0.80, 0.42, 0.18);
            o.Alb = M.Mix(dark, starColor, Math.Pow(M.Clamp01(g), 1.3));
            o.Height = 0.5;
        }
    }
}
